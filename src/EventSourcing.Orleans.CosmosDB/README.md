# Continuum.EventSourcing.Orleans.CosmosDB

An [Azure Cosmos DB](https://learn.microsoft.com/azure/cosmos-db/) log-consistency provider for [Microsoft Orleans](https://learn.microsoft.com/dotnet/orleans/) journaled grains. Each grain's events are stored as items in a Cosmos DB container. No grain storage provider is needed unless a grain opts in to snapshots with `[SnapshotEvery]`; see [Snapshots](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#snapshots).

The storage design is based on [Eveneum](https://github.com/Eveneum/Eveneum) (MIT).

## Install

```
dotnet add package Continuum.EventSourcing.Orleans.CosmosDB
```

## Configure

The provider resolves a keyed `CosmosClient` using `ConnectionName`, and a keyed `IGrainStorageSerializer` and `ITypeMapper` using `TypeMapperKey`, which defaults to `ConnectionName`. The serializer must produce JSON (for example `TypeMappedJsonGrainStorageSerializer`); event payloads are embedded as JSON in the Cosmos DB items. Item envelopes are serialized with source-generated System.Text.Json, so the provider is trimming and Native AOT compatible.

```csharp
siloBuilder.AddAzureCosmosDBBasedLogConsistencyProviderAsDefault(options =>
{
    options.ConnectionName = "cosmosdb";
    options.DatabaseName = "orleans";
    options.ContainerName = "events";
});
```

The database and container are not created by the provider. Create the container with the partition key path `/streamName`; each grain's events and stream header are stored in that grain's partition so appends can be written in a single transactional batch.

<!-- TODO: Once the examples exist, document the recommended container setup (indexing policy, infrastructure-as-code snippet) and link to the Aspire local-development example. -->

Options can also be bound from configuration. `GrainStorageSerializer`, `TypeMapper`, `StreamNameFormatter` and `EventIdGenerator` cannot be bound; set them in code or let them be resolved from `TypeMapperKey` and the defaults.

| Option | Default | Description |
| --- | --- | --- |
| `ConnectionName` | (required) | Key used to resolve the client. |
| `TypeMapperKey` | `ConnectionName` | Key used to resolve the serializer and type mapper. Event type names don't depend on the connection, so providers on different connections can share one key and one set of registrations. |
| `DatabaseName` | (required) | Cosmos DB database holding the event container. |
| `ContainerName` | (required) | Cosmos DB container events are written to. |
| `BatchSize` | `100` | Maximum operations per transactional batch (2-100). An append is written atomically with the stream header, so at most `BatchSize - 1` events can be appended per write. |
| `QueryMaxItemCount` | `1000` | Maximum items returned per query page. |
| `StreamNameFormatter` | `{ServiceId}/{GrainId}` | Stream name (partition) for a grain. |
| `EventIdGenerator` | `Guid.CreateVersion7` | Event id for each appended event. |
| `TypeMapKinds` | `DomainEvent \| Metadata` | Which type map is used to name stored events. |
| `StartupConnectionTimeout` | `00:00:30` | How long silo startup retries when Cosmos DB is unreachable while validating the container. |
| `RequestChargeWarningThreshold` | `50` | Operations consuming more request units (RUs) than this are logged as warnings; others are logged at debug level. |
| `InitStage` | `ApplicationServices` | Silo lifecycle stage the provider initializes in. |

## Multi-tenancy

Tenant grains use Orleans.Multitenant keys, `{TenantId}|{Key}`. The tenant stays inside the grain ID, so the default stream name is `{ServiceId}/{GrainId}` for tenant grains too. Tenant IDs must not be empty or contain `|`, and must not contain characters Cosmos DB does not allow in `id` values (`/ \ ? #`).

To give tenants their own connection, database or container, register the provider with `AddMultitenantAzureCosmosDBBasedLogConsistencyProvider`:

```csharp
services.AddMultitenantAzureCosmosDBBasedLogConsistencyProvider("Default",
    (tenantId, options) =>
    {
        if (dedicatedTenants.Contains(tenantId))
        {
            options.ConnectionName = $"cosmosdb-{tenantId}";
            options.ContainerName = $"events-{tenantId}";
        }
    },
    ob => ob.Configure(options =>
    {
        options.ConnectionName = "cosmosdb";
        options.DatabaseName = "app";
        options.ContainerName = "events";
    }));
```

- A tenant's options start from a copy of the provider's options, then the callback runs. Grains without a tenant use the provider's own storage.
- `TypeMapperKey` is already filled in from the provider's options, so a tenant that changes only `ConnectionName` keeps the provider's serializer and type mapper. Register a keyed `CosmosClient` for every connection name; the serializer and type mapper are registered once. If the callback changes `TypeMapperKey`, they are resolved again for that key unless the callback set them.
- A tenant's storage is created on first use, which validates that its container exists. If that fails, the caller gets the exception, the next call retries, and the failure is logged as an error. Logging is throttled to once a minute only after a tenant has been failing for 5 minutes.
- Orleans.Multitenant's `AddMultitenantGrainStorage` cannot be used with this provider.

## Multi-stream transactions

Multi-stream transactions are not supported. A Cosmos DB transactional batch is limited to one partition key, and each grain's stream is its own partition, so events for several grains cannot be saved atomically. A grain on this provider can still use `BindWithStreamTransaction` for its own events, but preparing a participant fails when the transaction is saved. Use the KurrentDB provider for grains that need multi-stream transactions.

## Correlation and causation IDs

Each event item records its business process as `correlationId` and the event it reacts to as `causationId`. [Following a business process](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#following-a-business-process) describes how they are set.

To see a whole process, query by `correlationId`. Its events are usually in several streams, and the container is partitioned by stream, so that is a cross-partition query: fine for looking into a problem, costly on a busy path.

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
| `continuum.eventsourcing.cosmosdb.request_charge` | `{request_unit}` | Request units consumed per operation. |

Metrics are tagged with `db.system.name`, `db.operation.name`, `continuum.provider.name`, `continuum.grain.type` and, on failure, `error.type`. Each operation also produces a span that additionally carries the grain id, stream name, event count and request charge; Cosmos DB SDK spans appear as its children.

When an append is traced and sampled, its trace and span IDs are stored with each event (`traceId` and `spanId`), so subscriptions can continue or link to the trace. That is the append's own span when `EventSourcingTelemetry.ActivitySourceName` is collected, otherwise the caller's.
