# Multi-stream transactions

Status: **Implemented**, including the [confirmed event cache](#reading-committed-events). Still planned: [automatic retry](#automatic-retry-on-a-version-conflict-planned). The [commit notification](#commit-notification-set-up-by-the-app) is set up by the app, not by Continuum. Transactions do not depend on any of them. For usage, see the [Domain.Orleans README](../../src/Domain.Orleans/README.md).

## Goal

Let one command append events to several grains' streams atomically, so either every grain's events are committed or none are.

## Provider support

- **KurrentDB only.** KurrentDB 26.1+ can append records to multiple streams in one call (`appendRecords`), with an expected version per stream. The KurrentDB log-consistency provider uses it to commit a transaction.
- **Cosmos DB is not supported.** A Cosmos transactional batch is limited to one partition key, and each grain stream is its own partition.

## Shape

### Coordinating grain

- Uses `BindWithStreamTransaction`, the same Result extension used for single-stream commands. Its callback receives an `ICoordinatingStreamTransaction`: `Apply`/`Evolve` change the coordinator's own stream, and `PrepareAsync` enlists participants. With no participants it is a normal single-stream save.
- Calls `PrepareAsync` on each secondary grain, collects the prepared events, and has the KurrentDB log provider commit them in a single `appendRecords` call alongside its own events, in the order the business logic generated them. A grain can be prepared more than once in a transaction; each later command sees the events already prepared, and only its new events are returned.
- On success, calls `CommitAsync` on each secondary grain. On failure, calls `RollbackAsync`.
- **Always writes at least one event.** If a command would not produce an event on the coordinator's own stream, a different grain should coordinate it.
- **Separate append route.** A coordinated transaction goes through `IMultiStreamLogConsistentStorage.AppendAsync`, which takes the streams with their expected versions and the ordered events, instead of the single-stream append.
- **Ambiguous outcomes use the existing check.** The append is atomic, so the coordinator's own stream commits with every other stream. Reading back the transaction ID on its own stream with `GetTransactionIdAsync`, as single-stream appends already do, tells it whether the whole transaction committed.
- **A concurrency conflict is returned to the caller.** On a version conflict on any stream, nothing is appended, the secondary grains are rolled back, and the command returns the optimistic concurrency conflict error, the same as a single-stream save. The caller decides whether to call the command again, which prepares every secondary grain again against its current state.

### Secondary grains

- **Opt-in.** A grain must explicitly allow a command to take part in a coordinated transaction, using a command mapper similar to the event-to-handler mapping. Nothing joins a transaction automatically.
- **Core method pattern (only for opted-in commands).** A command that supports transactions puts its logic in a core method that takes the command and an `IStreamTransaction` and applies events without saving. The normal command method calls the core method through `BindWithStreamTransaction`, so a normal call can always expect its events to be committed. `OnTransaction<TCommand>(core)` registers the same core method for `PrepareAsync`, which runs it on a framework-created `IStreamTransaction` and returns the events instead of saving them. Participants never receive the coordinating transaction, so they cannot start nested transactions. Commands that do not support transactions are written as usual, and preparing them throws `NotSupportedException`.
- **Interleaving (convention).** Queries may use `[ReadOnly]` or `[AlwaysInterleave]`; command methods should not. A prepare never changes the grain's state, so an interleaved query only sees the pre-commit state, and a command that commits during a prepare makes the expected version fail, so the transaction ends in a concurrency conflict.
- **`PrepareAsync`** runs the registered core method and returns the events without saving them. The grain also chooses the stream targets of its own events, so they are the same whether it saves an event itself or prepares it for another grain.
- **Events are optional.** A secondary grain may return no events.
- **Expected version is usually required, but optional.** Most secondary grains return an expected version, and the append checks it, so the transaction only commits if that grain's stream has not changed since it prepared. A grain may instead ask for no version check. That must be an explicit "any version" value, not `0`: versions are event counts, so `0` already means the stream has no events. A grain that returns no events and no version check has nothing to add to the append.
- **No waiting.** A secondary grain does not block other commands while it holds a prepared transaction. Optimistic concurrency covers it: if another command changes its stream first, the expected version no longer matches, the append fails, and the coordinator returns a concurrency conflict. An opt-in lock could be added later if conflicts on busy grains become a problem.
- The grain holds the prepared transaction's information until it is resolved.
- **`CommitAsync`** tells the grain the append succeeded. The grain discards the prepared transaction and refreshes from its stream (`RefreshNow`), which reads only the events after its confirmed version. It does not apply the prepared events in memory: the refresh is one small read, works when the append had no version check, and keeps every resolution path identical.
- **`RollbackAsync`** tells the grain to discard the prepared transaction.
- **`CommitAsync` and `RollbackAsync` are one-way (`[OneWay]`).** The coordinator has nothing to do with their result, and a lost call is covered by the timer. `PrepareAsync` stays a normal call, since the coordinator needs its result and any business error.
- **Idempotent resolution.** `CommitAsync` and the timer both discard the prepared data and refresh, and a refresh only reads events after the confirmed version. `CommitAsync` refreshes even when the grain does not know the transaction, since it may have been reactivated after it prepared. The timer does nothing once the transaction is resolved.
- **Read-your-writes on secondary grains is not guaranteed.** A query that reaches a secondary grain before it handles `CommitAsync` may see the previous state.
- **Timeout.** A timer fires when neither `CommitAsync` nor `RollbackAsync` arrives. The transaction may have committed without `CommitAsync` reaching the grain, so it discards the prepared transaction and refreshes from its stream.

### Timeouts

- The coordinator's transaction timeout and the secondary grains' timers are tied together: the coordinator must give up before any secondary grain's timer fires.
- The coordinator's timeout is 30 seconds unless the caller gives one. It passes its remaining time to `PrepareAsync`, and each secondary grain sets its timer to that time plus a 5 second buffer. Passing a duration rather than an absolute deadline avoids relying on clocks agreeing across silos.
- `PrepareAsync` throws a `TimeoutException` once the timeout has passed. The append itself does not check it, so a transaction whose own logic runs long after the last prepare can still be appended after the secondary grains' timers fire. Expected versions still guard that append, and `CommitAsync` still makes each grain refresh.

### Commit notification (set up by the app)

A commit notification shortens how long a secondary grain can stay behind when `CommitAsync` is lost, which is up to about 35 seconds with the default timeout. Without one, the timer still makes the grain catch up. Continuum does not provide it, because the app chooses the stream provider and what publishes to it.

- The app publishes the transaction ID to each secondary grain on a non-replayable stream once the transaction has committed. `TransactionId` is available on the coordinating transaction.
- The secondary grain has an implicit subscription to that stream, and its handler calls its own `CommitAsync(transactionId)`, which discards the prepared transaction and refreshes. Calling it more than once is safe.

## Reading committed events

This is a separate read feature, not part of committing a transaction. For usage, see the [Domain.Orleans README](../../src/Domain.Orleans/README.md#read-models-from-the-grains-own-events).

Behavior grains keep internal state only for command logic. Queries on them return a read model or DTO built from events, never the internal state, and should stay small; heavy reads belong in projections. A query never refreshes or otherwise changes the grain.

- **Confirmed event cache (opt-in per grain type).** A `[KeepConfirmedEvents]` attribute on the grain class turns it on; it is off by default. It keeps events in memory for as long as the grain is active, so it suits grains with short streams, or grains that use `[SnapshotEvery]`.
- **The cache lives in `LogViewAdaptor`, never on the state.** It is not serialized, not in snapshots, and not deep-copied into stream transactions. The adaptor already sees every confirmed event: the activation read, the grain's own appends, and refreshes. Prepared events never reach it.
- **It never causes an extra read.** It only keeps events the grain has read anyway, and does not load older ones later.
- **One method returns the history.** The protected `GetConfirmedHistory()` method on `EventDrivenGrain` and `EventDrivenStateMachineGrain` returns the snapshot (if there is one), its version, and the confirmed events after it. A query's read model starts from the snapshot and applies those events. Without the attribute, or with a log-consistency provider that is not Continuum's, it reads the events from storage and returns no snapshot.
- **`RetrieveConfirmedEvents` uses it too.** It returns the kept events when they cover the whole requested range, and otherwise reads storage, for example for events before the snapshot.
- **The snapshot is a copy.** The adaptor changes the confirmed view as events arrive, so the cache copies it when a snapshot is loaded or saved. Queries share that copy and must not change it.

| Grain | Snapshot returned | Events returned |
|---|---|---|
| No `[SnapshotEvery]` (almost every grain) | None | Every confirmed event |
| `[SnapshotEvery(n)]` | The latest one | The events after it, about `n` at most; dropped when the next snapshot is saved |
| `[LoadMostRecentEventsOnly(n)]` | None | The last `n` events |

## Carrying transaction data through the log view adaptor

Secondary appends are not wrapped in a domain event. Orleans passes every submitted event to `UpdateView` for tentative state, then to the confirmed view, then to storage, so a wrapper event would have to be unwrapped on every one of those paths.

Instead, the data travels on the pending submission entry:

- `LogViewAdaptor` uses a submission entry type derived from `SubmissionEntry<TLogEntry>` with an extra transaction field. Single-stream saves leave it `null`.
- The coordinator exposes its pending transaction through `ITransactionSubmissionSource`, raises its own events as conditional events, and clears the pending transaction in a `finally`. `MakeSubmissionEntry` stamps it onto each entry it creates. This is safe because submission runs synchronously in one grain turn.
- Only the coordinator's own events reach `UpdateView` and storage as coordinator events.
- `WriteAsync` reads the batch with `GetCurrentBatchOfUpdates()`. It writes only the leading entries that belong together: one transaction's entries through `IMultiStreamLogConsistentStorage.AppendAsync`, or a run of normal entries through the single-stream append. A transaction is always written on its own, and the rest stay pending for the next write.
- Retries reuse the payload because it stays on the pending entries until Orleans removes the written range. When the coordinator's own stream has moved, Orleans drops the stale conditional entries with their payload. When only a secondary grain's stream has moved, the coordinator's version is unchanged and Orleans would keep retrying, so the adaptor drops the entries itself and reports the conflict on the transaction.
- The coordinator always has at least one event, so the payload always has an entry to ride on.
- Ambiguous outcomes are resolved on the coordinator's stream with `GetTransactionIdAsync`, since the same transaction ID is written to every stream in the append.
- Each event's cause is recorded when it is applied, in the coordinator's and the participants' sessions, and travels with the prepared events. It is never read while writing, because one write can combine events from several calls.


## Existing building blocks

- Event metadata already records the transaction ID, the total event count, the event count for the event's own stream, and the event's index. Single-stream appends set both counts to the same value. Appends spanning several streams also record the coordinating grain's ID, for diagnostics only.
- `ILogConsistentStorage.GetTransactionIdAsync` reads back the transaction ID at a version, which lets a writer find out whether an append that threw was actually committed.

## Storage layer (implemented)

- `IMultiStreamLogConsistentStorage` (EventSourcing.Orleans) extends `ILogConsistentStorage` with `AppendAsync(IReadOnlyList<LogStream> streams, IReadOnlyList<LogRecord<TLogEntry>> records, Guid transactionId)`, which returns each stream's new version. It is store-agnostic; grains and the coordinator depend only on it, never on KurrentDB types.
- `LogStream` is one grain's log: grain type, grain ID, and a nullable expected version. `null` means no version check; `0` means the log must not exist. A grain may appear only once, and the first is the coordinator.
- `LogRecord<TLogEntry>` is one event: the index of its stream, the entry, its optional stream targets, and its optional cause (correlation and causation IDs). Records are appended in the given order across all streams, and at least one is required. A stream with an expected version and no records is only checked.
- A version conflict on any log throws `LogAppendConflictException` (an `InconsistentStateException`) listing each `LogAppendConflict` (grain, expected version, actual version). Nothing is appended. A missing log reports actual version 0.
- The KurrentDB implementation maps this to `AppendRecordsAsync` (KurrentDB.Client 1.6.0, server 26.1+) with one `AppendRecord` per entry and one `StreamStateCheck` per expected version, and translates `AppendConsistencyViolationException` to `LogAppendConflictException`. Transaction metadata uses the total event count as the transaction size and each stream's event count as its partition size.
- A transaction cannot span tenants. `TenantLogConsistentStorage` routes a multi-stream append to the shared tenant's storage and throws `ArgumentException` when the grains belong to different tenants (a grain without a tenant counts as its own group).
- Verified against KurrentDB 26.1 and 26.2: atomic commit across streams, full rollback when any check fails, check-only streams, and per-stream metadata.

## Subscribers and projections

- **Catch-up subscriptions keep a transaction together.** The Orleans stream provider delivers a transaction's events as one batch to each Orleans stream it wrote to, and `ProjectionGrain` applies a batch with one state write, so a projection never stores part of the transaction events it receives in that batch.
- **One projection over the whole transaction.** `GetStreamTargets` with `Transaction` scope sends every event of the transaction to an additional grain's stream.
- **Separate projection grains update independently.** Two projections fed by the same transaction can briefly disagree.
- **Filters and incomplete transactions.** When a subscription cannot read all of a transaction's events, `PartialTransactionHandling` decides what happens; the default halts.
- **Persistent subscriptions do not give this guarantee.** They are for consumers that tolerate dropped and out-of-order events.

## Limits

- **A transaction cannot span tenants.** This is enforced.
- **Every grain in a transaction must use the same KurrentDB connection.** The coordinator's storage appends every stream. This is deliberately not checked: a tenant is never split across databases, so grains of the same tenant always share a connection.

## Automatic retry on a version conflict (planned)

Today the conflict error is returned to the caller. Whether the retry belongs in Continuum or in the app is not decided.

- **It has to rerun the whole command.** Commands check `State` before they call `BindWithStreamTransaction`, so a retry inside `BindWithStreamTransaction` would skip those checks and apply events the new state may not allow.
- **An app can do it today** by calling the command again when the error code is `ContinuumErrorCodes.OptimisticConcurrencyConflict`. Each attempt begins a new transaction with its own ID and timeout.
- **Continuum could offer an opt-in helper** that takes the whole command and a number of attempts. The app would still choose which commands to retry.
- **A secondary grain that missed `CommitAsync` can conflict again.** `RollbackAsync` does not refresh, so the grain keeps preparing with its old version until its timer fires or a commit notification arrives. Making it refresh after a conflict would be a change in Continuum, wherever the retry itself lives.
