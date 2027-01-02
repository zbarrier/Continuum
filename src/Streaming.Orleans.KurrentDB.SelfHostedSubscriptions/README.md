# Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions

[KurrentDB](https://www.kurrent.io/) subscriptions that you host yourself in a worker service or process. Your process runs the subscription and stores its own checkpoints. If you want Orleans to run the subscription and deliver events through Orleans streams, use `Continuum.Streaming.Orleans.KurrentDB.StreamProvider` instead.

Only catch-up subscriptions are supported. KurrentDB persistent subscriptions (server-managed consumer groups) are not currently supported in this package.

## Install

```
dotnet add package Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions
```

## Use

Each subscription reads exactly one source. Pick the base class and matching registration method for it, handle each batch in `OnNextBatchAsync`, and register a checkpoint store such as `AddKurrentDBCheckpointStore`. The subscription then runs once on [each KurrentDB connection](#connections).

The registration method adds the subscription as a hosted service, so it starts and stops with the host. Hosted services start in registration order: when a subscription calls grains from the same silo, register it after `UseOrleans` so the silo is running before the first batch arrives.

| Source | Derive from | Register with |
| --- | --- | --- |
| `$all`, optionally filtered by overriding `Filter` (any KurrentDB `IEventFilter`) | `KurrentDBAllStreamCatchupSubscription<TSubscription, TOptions>` | `AddKurrentDBAllStreamCatchupSubscription(MySubscription.Info)` |
| One named stream, such as `$ce-{Category}` or a custom projection stream, by overriding `StreamName` | `KurrentDBStreamCatchupSubscription<TSubscription, TOptions>` | `AddKurrentDBStreamCatchupSubscription(MySubscription.Info)` |

- `$all` subscriptions checkpoint the `$all` commit position and deliver events appended in one transaction in the same batch.
- A `Filter` can let through only part of a transaction. `BufferOptions.PartialTransactionHandling` decides what happens: `Halt` (default) logs a critical error and stops without checkpointing past it; `DeliverAndWarn` delivers what was received with a warning; `Deliver` delivers it with a debug log. A transaction is only treated as partial once confirmed: an event from another transaction arrives, or, after about 5 seconds of quiet, a short read of `$all` with the same filter finds no more of it. A failed or timed-out read confirms nothing, so the subscription keeps waiting and checks again.
- `$all` subscriptions exclude `$`-prefixed system events (links, metadata, checkpoints) by default with `EventTypeFilter.ExcludeSystemEvents()`. Overriding `Filter` replaces that default; prefer prefix filters over regular expressions, and return `null` only to read every event.
- Stream subscriptions checkpoint the stream revision and must not name `$all`.
- Link events are resolved to the events they point at (`ResolveLinkTos`, on by default), which `$ce-` and other projected link streams need.
- With no stored checkpoint, a subscription reads from the beginning of its source. Set `StartFromNow` to start at the latest event instead; that position is saved as the checkpoint right away, and a stream that doesn't exist yet is read from its first event.
- An event whose type can't be mapped stops the subscription (`UnknownEventTypeBehavior.Halt`, the default) without saving a checkpoint past it. Set `UnknownEventTypeBehavior.Skip` to log and continue. For `$all`, use `Filter` to read only the event types the subscription handles.

Options are bound from `Continuum:KurrentDB:Subscriptions:{Name}`, where `{Name}` is the subscription name. Set `Enabled` to `false` to keep a registered subscription from starting. `ConnectionNames` limits the [connections](#connections) it runs on.

```json
{
  "Continuum": {
    "KurrentDB": {
      "Subscriptions": {
        "Projections-V1": {
          "Enabled": true,
          "ConnectionNames": [ "kurrentdb" ],
          "StartFromNow": false
        }
      }
    }
  }
}
```

## Connections

Register a subscription once and it runs on every KurrentDB connection of the application, for example one database shared by most tenants and a dedicated one for each of the others. A connection is a `KurrentDBClient` registered as a keyed singleton, and its key is the connection name.

```csharp
foreach (var connectionName in new[] { "shared", "tenant-0042" })
{
    builder.AddKeyedKurrentDBClient(connectionName);
    builder.AddKurrentDBCheckpointStore(connectionName);
}

// Every connection stores the same event types, so they share one type mapper and serializer.
builder.Services.AddDefaultTypeMapAttributeMappers("shared", TypeMapKinds.DomainEvent | TypeMapKinds.Metadata);
builder.AddTypeMappedJsonGrainStorageSerializer("shared", requireStoredType: true);
builder.Services.Configure<KurrentDBCatchupSubscriptionOptions>(OrderNumberIssuerSubscription.Info.Name,
    options => options.TypeMapperKey = "shared");

builder.Services.AddScoped<OrderNumberIssuer>();
builder.AddKurrentDBAllStreamCatchupSubscription(OrderNumberIssuerSubscription.Info);
```

- **One instance per connection.** Each connection has its own instance of the subscription, in its own dependency injection scope. Register the handlers it uses as **scoped**, so each connection has its own handler too. Singletons are shared by every connection and called by them at the same time. The scope lasts as long as the subscription, not one batch.
- **Which connection.** The subscription has a `ConnectionName` property. A scoped service can inject `KurrentDBSubscriptionContext`.
- **Independent.** A connection that stops on a batch it could not process leaves the others running. A missing registration or an invalid stream name still stops the host.
- **Found at startup.** Adding a connection takes a restart.
- **Some connections only.** Set `ConnectionNames` to limit a subscription. Do this when a connection is not meant to be read, such as one that only stores checkpoints.
- **Same database twice.** When two names point at the same server or cluster, the first one registered is used and the other is ignored with a warning, so no event is handled twice. The addresses are compared as written: two different host names for one server are not recognized.
- **Names are permanent.** The connection name is part of the checkpoint key, so renaming a connection starts its subscriptions from the beginning. So does changing which of two names for one database is registered first.

### Checkpoint store

Each connection has its own checkpoint. The store is the first of these that is set:

1. `CheckpointStore` in the options, or the store keyed by `CheckpointConnectionName`. Every connection then shares it, for example one Azure Table.
2. The store keyed by the connection being read, such as `AddKurrentDBCheckpointStore(connectionName)`, which keeps the checkpoints in the database they belong to.
3. The default (not keyed) `ICheckpointStore<ulong>`.

A handler that saves its position together with its own data can use the subscription's `CheckpointKey`.

### Serializer, type mapper and stream name parser

The serializer and type mapper are resolved by `TypeMapperKey`, which defaults to the name of the connection being read. Set it to one key when every connection stores the same event types, so they share one set of registrations. The stream name parser is the one keyed by the connection, or `DefaultKurrentDBStreamNameParser`.

## Correlation and causation IDs

A handler that calls grains should link the events they produce to the event it is handling. When one call handles a whole batch, send each event's `ToCause()` with the command and have the grain pass it to `Apply(evt, cause)`. When a call is for one event, wrap it in `using (streamedEvent.BeginReaction())`. Without either, the grain's events begin a new, unrelated process. See [Following a business process](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#following-a-business-process).

## Event size

- **Events must not exceed 1 MB**, data and metadata combined. This is KurrentDB's default maximum append size.
- **Keep metadata under 16 KB.** Metadata is carried with every event, so use it for small values such as tenant and user details, and keep the payload in the event data.

## Monitor

Add a worker-wide health check with `builder.Services.AddHealthChecks().AddKurrentDBCatchupSubscriptions()`. It reports Unhealthy when any subscription has stopped on a batch it could not process on any connection (it stays stopped until the worker is fixed and restarted), Degraded while any subscription is reconnecting or retrying a batch, and Healthy otherwise.

Metrics are recorded with `System.Diagnostics.Metrics` on the meter `KurrentDBCatchupSubscriptionMetrics.MeterName` (`Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions`), tagged with `continuum.subscription.name` and `continuum.connection.name`: events and batches processed, batch retries, reconnects, failures, batch duration and a subscription state gauge. To export them with OpenTelemetry, add the meter: `.WithMetrics(m => m.AddMeter(KurrentDBCatchupSubscriptionMetrics.MeterName))`.

### Tracing

Batches are traced with the activity source `KurrentDBCatchupSubscriptionTracing.ActivitySourceName`, which has the same name as the meter. To export the traces with OpenTelemetry, add the source: `.WithTracing(t => t.AddSource(KurrentDBCatchupSubscriptionTracing.ActivitySourceName))`.

Each batch is a span with a child span per attempt to handle it, so a retried batch shows every failed attempt, with its exception, next to the one that succeeded. Work done in `OnNextBatchAsync`, such as grain calls, is traced under its attempt.

- **Trace.** The KurrentDB client stores the trace an event was appended in with the event, but only when the app writing it collects the client's own traces (Aspire's KurrentDB client integration does by default). A batch holding a single transaction continues that transaction's trace. A batch holding several, or any event without a trace, starts its own trace, with a span link to each transaction's.
- **Tags.** The batch span has `continuum.subscription.name`, `continuum.connection.name`, `continuum.stream.name`, `continuum.event.count`, `continuum.batch.first_position`, `continuum.batch.last_position` and `continuum.batch.attempt.count`. Attempt spans have `continuum.subscription.name` and `continuum.batch.attempt`.
- **Errors.** A failed attempt is marked as an error. The batch is only marked as one when it stops the subscription, not when a retry succeeds.
- **While a batch is retrying**, its failed attempts are exported as they happen, but the batch span is only exported once the batch is done.
- **Link limit.** OpenTelemetry exports at most 128 links per span by default. Raise `OTEL_SPAN_LINK_COUNT_LIMIT` when `BufferOptions.MaxEventsPerProcessLoop` (100 by default) is set higher.
- **Sampling.** Events don't store whether their trace was sampled, so it is treated as sampled.
