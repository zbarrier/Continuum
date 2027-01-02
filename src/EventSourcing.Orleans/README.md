# Continuum.EventSourcing.Orleans

Shared [Microsoft Orleans](https://learn.microsoft.com/dotnet/orleans/) log-consistency support for Continuum event-sourced grains. Storage providers such as `Continuum.EventSourcing.Orleans.KurrentDB` and `Continuum.EventSourcing.Orleans.CosmosDB` build on it.

## Install

```
dotnet add package Continuum.EventSourcing.Orleans
```

## Contents

- `LogViewAdaptor` - the Orleans log view adaptor used by journaled grains. Events are appended to an `ILogConsistentStorage`, which is the source of truth. A grain can opt in to [snapshots](#snapshots); most should not.
- `ILogConsistentStorage` - the event log abstraction that storage providers implement: read, read the most recent events, append with optimistic concurrency, and read back the transaction ID of an append.
- `ITransactionIdGenerator` - creates the transaction ID stored with every event of an append, so an append whose outcome is unknown can be recognized after a failure. Register your own implementation to replace the default (`Guid.CreateVersion7()`).
- `TenantLogConsistentStorage` - routes each grain to a tenant-specific or default `ILogConsistentStorage`.
- `EventSourcingTelemetry` - the activity source, meter and instrument names emitted by log-consistency storage providers.

Event metadata types are not in this package: `IEventMetadata` is in `Continuum.Core` and `EventMetadata` is in `Continuum.Core.Orleans`.

## Following a business process

Every event records a correlation ID and, when it is a reaction, a causation ID, so you can see what led to what:

- The **correlation ID** identifies one continuous process: a command and every automated reaction that follows from it. The next command from a person begins a new process, even for the same order.
- The **causation ID** is the ID of the event being reacted to. Events produced by a person's command have none.

| Event | Correlation ID | Causation ID |
| --- | --- | --- |
| `OrderSubmitted` (event A) | P1 | none |
| `OrderNumberIssued` (event B), reacting to A | P1 | A |
| `OrderNumberAssigned` (event C), reacting to B | P1 | B |
| `OrderCancelled`, a later command | P2 | none |

**Commands need no code.** A grain call without a cause begins a process, and the grains it calls share it.

**Reactions must say what they react to.** At the start of a stream handler:

```csharp
using var reaction = streamedEvent.BeginReaction();
```

**Batches keep a cause per event.** When one command handles reactions to several events, send each event's cause with the command and pass it to `Apply`. The events are still saved in one append:

```csharp
// In the handler
var requests = events.Select(e => new IssueNumber(e.Event.OrderId, e.ToCause())).ToArray();

// In the grain
transaction.Apply(new NumberIssued(request.OrderId), request.Cause);
```

Things to know:

- Nothing fails when a handler leaves out `BeginReaction` or `ToCause`. Its events silently begin a new process, so check for it in code review and tests.
- An event with no correlation ID, such as one written by another application, begins the process itself: reactions to it use its event ID as the correlation ID.
- `[ReadOnly]` methods don't begin a process, since queries produce no events, but they pass on the one they were called in. If a `[ReadOnly]` method called without a cause calls several commands on other grains, each begins its own process; use `EventCauseContext.Begin` to have them share one.
- Events raised with `RaiseEvent` outside a grain call, such as during activation, may have no cause. Timers count as grain calls, and each tick begins its own process.
- Only Continuum's log-consistency providers record causes. Orleans' own ignore them.
- These IDs are not trace IDs. A trace covers one operation and may not be sampled; a process can run for days and all its events are recorded.

[KurrentDB](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans.KurrentDB/README.md#correlation-and-causation-ids) and [Cosmos DB](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans.CosmosDB/README.md#correlation-and-causation-ids) describe how the IDs are stored and queried.

## Loading only the most recent events

A grain whose stream grows forever, such as a per-tenant number generator, can be marked with `[LoadMostRecentEventsOnly(count)]` (in `Continuum.Core.Orleans`). The adaptor then catches up from the log by reading only the grain's last `count` events, in one backwards read, instead of every event:

```csharp
[LoadMostRecentEventsOnly(100)]
public sealed class OrderNumberGeneratorGrain : EventDrivenGrain<OrderNumberGeneratorState, OrderNumberGeneratorEvent> { }
```

- On activation the state is always built from a new state and the last `count` events. These grains never use snapshots; see [`CES001`](#snapshots).
- The grain's version is still the log's real version, so appends keep optimistic concurrency.
- The state must not depend on older events: anything it needs from them is lost when it is rebuilt. For the state to be the same however it was built, it should keep only what its last `count` events give it, trimming older data itself as new events are applied.
- Providers implement this through `ILogConsistentStorage.ReadMostRecentAsync`.

## Snapshots

By default a grain reads its whole log when it activates, and needs no grain storage provider. That is the right choice for almost every grain: keep streams short, and use `[LoadMostRecentEventsOnly]` when the state only needs the latest events.

For the rare grain whose log grows very long and whose state needs all of it, `[SnapshotEvery(eventCount)]` (in `Continuum.Core.Orleans`) saves a snapshot of the state every `eventCount` events. Activation then reads the snapshot and only the events after it:

```csharp
[SnapshotEvery(1000, Version = 1)]
[StorageProvider(ProviderName = "Snapshots")]
public sealed class LedgerGrain : EventDrivenGrain<LedgerState, LedgerEvent> { }
```

- **Storage.** Snapshots are saved with the grain's Orleans grain storage provider: the one named by `[StorageProvider]`, or the default. Use durable storage; memory storage loses its snapshots when the silos restart.
- **When one is saved.** The count continues from the last snapshot, not from the activation. Events appended together are never split, so a snapshot can be saved slightly later than `eventCount` events.
- **Version.** Increase `Version` whenever the state class or its event handlers change. Snapshots of other versions are ignored, so the next activation rebuilds the state from the whole log and saves a new snapshot. If you forget, grains keep using state built by the old code.
- **Old versions stay in storage.** Each version has its own record name, `{GrainType}-snapshot-v{Version}`. Continuum does not delete the old records; delete them yourself once no silo runs the old code. Storage providers that ignore the record name keep one record per grain, which the new version overwrites. If such a provider doesn't return the ETag of a record it can't deserialize, delete the old record yourself, or no new snapshot is saved.
- **Failures never stop the grain.** The log is the source of truth. If a snapshot is missing or cannot be read, the state is built from the log. If one cannot be saved, a warning is logged and the save is tried again at the grain's next read or append.
- **Not with `[LoadMostRecentEventsOnly]`.** A grain with both attributes fails the build with `CES001`. If the rule is suppressed, the grain fails to activate.

### Snapshots in KurrentDB grain storage

`Continuum.Persistence.Orleans.KurrentDB` names stored state with its type mapper, so each snapshot type has to be registered before the silo starts:

```csharp
TypeMapRegistry.Register(
    typeof(SnapshotWithMetaData<LedgerState>), "ledger-snapshot", TypeMapKinds.Snapshot);
```

Without it, every save fails with a `TypeMappingNotFoundException` in the warning log, and the grain keeps reading its whole log. This provider keeps one record per grain, whatever the snapshot version, so a new version replaces the old snapshot even when the old one can no longer be deserialized.

## Keeping confirmed events in memory

`[KeepConfirmedEvents]` (in `Continuum.Core.Orleans`) makes the adaptor keep the confirmed events the grain reads or appends, so queries don't read storage. It is off by default.

- **Reading them.** Grains based on `Continuum.Domain.Orleans` call [`GetConfirmedHistory()`](https://github.com/zbarrier/Continuum/blob/main/src/Domain.Orleans/README.md#read-models-from-the-grains-own-events). `RetrieveConfirmedEvents` on any journaled grain also returns the kept events when they cover the whole requested range; otherwise it reads storage.
- **Memory.** The events stay in memory until the grain deactivates. Use it for grains with short streams, or together with one of the attributes below.
- **With `[SnapshotEvery]`** the grain keeps a copy of its latest snapshot and the events after it. Saving a snapshot drops the events it includes.
- **With `[LoadMostRecentEventsOnly(count)]`** it keeps only the last `count` events.
- **It never causes a read.** Only events the grain reads anyway are kept, and events that are not confirmed are never included.
- **Never change an event.** The kept events are the ones the state's event handlers received, so a handler that stores a collection from an event and changes it later must copy it first.

