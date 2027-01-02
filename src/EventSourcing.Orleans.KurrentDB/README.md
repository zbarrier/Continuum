# Continuum.EventSourcing.Orleans.KurrentDB

A [KurrentDB](https://www.kurrent.io/) (formerly EventStoreDB) log-consistency provider

## Install

```
dotnet add package Continuum.EventSourcing.Orleans.KurrentDB
```

## Configure

The provider resolves a keyed `KurrentDBClient` using `ConnectionName`, and a keyed `IGrainStorageSerializer` and `ITypeMapper` using `TypeMapperKey`, which defaults to `ConnectionName`.

```csharp
siloBuilder.AddKurrentDBBasedLogConsistencyProviderAsDefault(options =>
{
    options.ConnectionName = "kurrentdb";
});
```

Options can also be bound from configuration under `Orleans:EventSourcing:KurrentDB:{providerName}`. `GrainStorageSerializer`, `TypeMapper`, `StreamNameFormatter` and `EventIdGenerator` cannot be bound; set them in code or let them be resolved from `TypeMapperKey` and the defaults.

| Option | Default | Description |
| --- | --- | --- |
| `ConnectionName` | (required) | Key used to resolve the client. |
| `TypeMapperKey` | `ConnectionName` | Key used to resolve the serializer and type mapper. Event type names don't depend on the connection, so providers on different connections can share one key and one set of registrations. |
| `Credentials` | `UseDefault = true` | Connection default credentials, or an auth token / username and password. |
| `StreamNameFormatter` | `{GrainType}-{GrainKey}` | Stream name for a grain. The grain type becomes the KurrentDB category. |
| `EventIdGenerator` | `Guid.CreateVersion7` | Event id for each appended event. |
| `TypeMapKinds` | `DomainEvent` | Which type map is used to name stored events. |
| `InitStage` | `ApplicationServices` | Silo lifecycle stage the provider initializes in. |

## Stream names and categories

By default each grain's stream is named `{GrainType}-{GrainKey}`. KurrentDB takes a stream's category from the text before the first `-`, so the grain type becomes the category and `$ce-{GrainType}` subscriptions see every instance of that grain.

A grain type that itself contains `-`, such as `[GrainType("snack-grain")]`, would be filed under the truncated category `snack`. To catch this:

- The package includes analyzer `CKDB001`, which fails the build when a journaled grain declares a grain type containing `-`.
- At silo startup the provider rejects journaled grains it stores whose grain type contains `-`.

Remove the `-` from the grain type. If a journaled grain with `-` in its grain type is stored by a different log-consistency provider, suppress `CKDB001` for that grain with `[SuppressMessage("Continuum.EventSourcing.KurrentDB", "CKDB001")]`, or lower the rule in `.editorconfig` with `dotnet_diagnostic.CKDB001.severity = none`.

`StreamNameFormatter` can add identity to the stream name, for example the ServiceId when services share one KurrentDB instance. A custom formatter must keep the grain type before the first `-` so it remains the category. It is not a way around the grain type rule above. Tenants do not need a custom formatter; see below.

## Multi-tenancy

Tenant grains use Orleans.Multitenant keys, `{TenantId}|{Key}`, so their streams are named `{GrainType}-{TenantId}|{Key}`. The category is still the grain type, so one `$ce-{GrainType}` subscription covers every tenant. Tenant IDs must not be empty or contain `|`.

To give tenants their own connection, register the provider with `AddMultitenantKurrentDBBasedLogConsistencyProvider`:

```csharp
services.AddMultitenantKurrentDBBasedLogConsistencyProvider("Default",
    (tenantId, options) =>
    {
        if (dedicatedTenants.Contains(tenantId))
        {
            options.ConnectionName = $"kurrentdb-{tenantId}";
        }
    },
    ob => ob.Configure(options => options.ConnectionName = "kurrentdb"));
```

- A tenant's options start from a copy of the provider's options, then the callback runs. Grains without a tenant use the provider's own storage.
- `TypeMapperKey` is already filled in from the provider's options, so a tenant that changes only `ConnectionName` keeps the provider's serializer and type mapper. Register a keyed `KurrentDBClient` for every connection name; the serializer and type mapper are registered once. If the callback changes `TypeMapperKey`, they are resolved again for that key unless the callback set them. Tenants that share a connection share one client.
- A tenant's storage is created and validated on first use. If that fails, the caller gets the exception, the next call retries, and the failure is logged as an error. Logging is throttled to once a minute only after a tenant has been failing for 5 minutes.
- Orleans.Multitenant's `AddMultitenantGrainStorage` cannot be used with this provider.

## Grain storage

No grain storage provider is needed unless a grain opts in to snapshots with `[SnapshotEvery]`, which most grains should not. See [Snapshots](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#snapshots).

## Versions

Versions are event counts, as in Orleans: version 0 means no events and version n means n events have been written. KurrentDB stream revisions are zero-based, so the event at revision r produces version r + 1. The provider converts between the two internally; callers only ever see event counts.

## Transaction metadata

Each appended event's metadata records the append's transaction ID, the number of events in the append and the event's index within it, so subscribers can regroup events committed together. See `Continuum.EventSourcing.Orleans.KurrentDB.Abstractions`.

## Correlation and causation IDs

Each event's metadata also records its business process as `$correlationId` and the event it reacts to as `$causationId`, the names KurrentDB itself uses. [Following a business process](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#following-a-business-process) describes how they are set.

KurrentDB's `$by_correlation_id` system projection links every event of a process into one stream, `$bc-{correlationId}`. It is off by default: run the server with `--run-projections=All`, then enable the projection in the admin UI or start the server with `--start-standard-projections`, which enables all the system projections. It writes a link for every event that has a correlation ID, so it adds to the database's size and write load. Continuum doesn't need it.

`$traceId` and `$spanId` are separate: they identify the trace of the append, not the process.


## Telemetry

The provider publishes metrics through `System.Diagnostics.Metrics` and traces through `ActivitySource`, so no OpenTelemetry package is required. Register the names with OpenTelemetry (for example in Aspire service defaults):

```csharp
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddMeter(EventSourcingTelemetry.MeterName))
    .WithTracing(tracing => tracing.AddSource(EventSourcingTelemetry.ActivitySourceName));
```

| Metric | Unit | Description |
| --- | --- | --- |
| `continuum.eventsourcing.operation.duration` | `s` | Duration of read, get-last-version, append and get-transaction-id operations. |
| `continuum.eventsourcing.events` | `{event}` | Events read or appended; use the `db.operation.name` tag to separate reads from appends. |

Metrics are tagged with `db.system.name`, `db.operation.name`, `continuum.provider.name`, `continuum.grain.type` and, on failure, `error.type`. Each operation also produces a span that additionally carries the grain id, stream name and event count.
