# Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions

Azure Cosmos DB change feed subscriptions that you host yourself in a worker service or process. Your process runs the subscription; the Cosmos DB change feed processor stores progress in a lease container.

The subscriptions read the change feed of a container written by `Continuum.EventSourcing.Orleans.CosmosDB`.

## Install

```
dotnet add package Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions
```

## Use

Register it with `AddCosmosDBCatchupSubscription`. Options bind from `Continuum:CosmosDB:Subscriptions:{SubscriptionName}`, so a subscription named `Projections-V1` reads its settings from `Continuum:CosmosDB:Subscriptions:Projections-V1`. Values set in code with `Configure` are applied after configuration binding.

Each subscription is registered as a hosted service, so it starts and stops with the host. Hosted services start in registration order: when a subscription calls grains from the same silo, register it after `UseOrleans` so the silo is running before the first batch arrives.

```json
{
  "Continuum": {
	"CosmosDB": {
	  "Subscriptions": {
		"Projections-V1": {
		  "Enabled": true,
		  "ConnectionName": "EventStore",
		  "DatabaseName": "continuum",
		  "MonitoredContainerName": "events",
		  "LeaseContainerName": "leases",
		  "InstanceName": "worker-1",
		  "StartFrom": "Beginning",
		  "PollingInterval": "00:00:05",
		  "MaxItemsPerPoll": 500,
		  "UnknownEventTypeBehavior": "Halt"
		}
	  }
	}
  }
}
```

### Options

| Option | Default | Description |
| --- | --- | --- |
| `Enabled` | `true` | When `false`, the subscription is registered but does not start. |
| `ConnectionName` | (required) | Name of the keyed `CosmosClient` to use. |
| `TypeMapperKey` | `ConnectionName` | Name of the keyed serializer and type mapper to use. Subscriptions on different connections can share one key and one set of registrations. |
| `DatabaseName` | (required) | Database that holds the monitored and lease containers. |
| `MonitoredContainerName` | (required) | Container whose change feed is read (the event store container). |
| `LeaseContainerName` | (required) | Container where the change feed processor stores leases (progress). |
| `InstanceName` | (required) | Unique name of this host. Instances with the same subscription name share the leases and split the work. |
| `StartFrom` | `Beginning` | `Beginning`, `Now`, or `DateTime`. |
| `StartFromDateTime` | `null` | Start time when `StartFrom` is `DateTime`; required in that case. |
| `PollingInterval` | `00:00:05` | Delay between change feed polls. Must be between 100 milliseconds and 1 minute. |
| `MaxItemsPerPoll` | `500` | Maximum number of items read per poll. Must be between 1 and 10,000. |
| `UnknownEventTypeBehavior` | `Halt` | What to do with an event whose type the type mapper cannot resolve. See below. |

### Starting position

The starting position applies only when no leases exist yet for the subscription. Once leases exist, the subscription always resumes from the stored leases, so changing `StartFrom` later has no effect. To reprocess from a new position, use a new subscription name (for example `Projections-V2`) or delete its leases.

### Unknown event types

With `Halt` (the default), an event whose type isn't mapped fails the batch. The change feed processor retries the lease without moving past the event, and the subscription reports `Retrying` in health checks and metrics until you deploy a type mapping for it. Choose `Skip` only when the container is expected to hold events this subscription can't read; skipped events are logged as warnings and are not delivered.

## Health checks

The change feed processor retries a batch that fails in your handler until it succeeds, so a subscription never stops on its own. Add a health check that reports `Degraded` (or the failure status you choose) while any subscription is retrying a failed batch:

```csharp
builder.Services.AddHealthChecks().AddCosmosDBCatchupSubscriptions();
```

## Metrics

Subscriptions record metrics with the meter named by `CosmosDBCatchupSubscriptionMetrics.MeterName`. Collect them with OpenTelemetry:

```csharp
builder.Services.AddOpenTelemetry().WithMetrics(metrics => metrics.AddMeter(CosmosDBCatchupSubscriptionMetrics.MeterName));
```

| Instrument | Description |
| --- | --- |
| `continuum.subscription.events.processed` | Events handled successfully. |
| `continuum.subscription.batches.processed` | Batches handled successfully. |
| `continuum.subscription.batch.duration` | Time taken to handle a batch successfully, in seconds. |
| `continuum.subscription.batch.retries` | Batches that failed in the handler and will be retried. |
| `continuum.subscription.errors` | Change feed processor errors not raised by the handler, such as lost leases. |
| `continuum.subscription.state` | 0 starting, 1 running, 2 retrying, 3 stopped. |

Every measurement is tagged with `continuum.subscription.name`.

## Tracing

Batches are traced with the activity source `CosmosDBCatchupSubscriptionTracing.ActivitySourceName`, which has the same name as the meter. Collect them with OpenTelemetry:

```csharp
builder.Services.AddOpenTelemetry().WithTracing(tracing => tracing.AddSource(CosmosDBCatchupSubscriptionTracing.ActivitySourceName));
```

Each delivery of a batch to `HandleStreamEventsAsync` is a span, and work done in it, such as grain calls, is traced under that span.

- **Trace.** `Continuum.EventSourcing.Orleans.CosmosDB` stores the trace an event was appended in with the event, but only when that trace is sampled. A batch holding a single append continues that append's trace. A batch holding several, or any event without a trace, starts its own trace, with a span link to each append's.
- **Tags.** `continuum.subscription.name`, `continuum.connection.name`, `continuum.lease.token`, `continuum.event.count`, `continuum.batch.first_position`, `continuum.batch.last_position`, `continuum.batch.attempt`, `db.system.name` and `db.collection.name` (the monitored container). Positions are the `_lsn` of the first and last event.
- **Retries.** The change feed processor redelivers a failed batch, so every failed attempt is a span of its own, marked as an error with its exception. `continuum.batch.attempt` counts them. The count is kept in memory, so it starts again at 1 after a restart or when another instance takes over the lease.
- **Not traced.** Batches without events, and failures before the handler is called, such as an unknown event type. Those are reported by the logs, metrics and health check.
- **Link limit.** OpenTelemetry exports at most 128 links per span by default, and `MaxItemsPerPoll` is 500 by default. Raise `OTEL_SPAN_LINK_COUNT_LIMIT` if you need a link to every append of a large batch.
