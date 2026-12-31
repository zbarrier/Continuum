# Continuum.Streaming.Orleans.KurrentDB.Abstractions

[KurrentDB](https://www.kurrent.io/) support shared by Continuum's stream provider and self-hosted subscriptions: connections, the KurrentDB checkpoint store, stream name parsing and partial transaction handling.

## Install

```
dotnet add package Continuum.Streaming.Orleans.KurrentDB.Abstractions
```

You normally install one of the packages that bring it in instead:

- [Continuum.Streaming.Orleans.KurrentDB.StreamProvider](https://github.com/zbarrier/Continuum/blob/main/src/Streaming.Orleans.KurrentDB.StreamProvider/README.md) delivers events to grains through Orleans streams.
- [Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions](https://github.com/zbarrier/Continuum/blob/main/src/Streaming.Orleans.KurrentDB.SelfHostedSubscriptions/README.md) delivers batches of events to your own handlers.

## Connections

A connection is a keyed `KurrentDBClient`, and its key is the connection's name:

```csharp
builder.Services.AddKeyedSingleton("kurrentdb",
	(_, _) => new KurrentDBClient(KurrentDBClientSettings.Create(connectionString)));
```

`KurrentDBConnections` finds the registered connections at startup, so that a catch-up subscription can run once on each. If two of them are the same database, the first is used and a warning is logged.

Connection names are stored in checkpoints and stream positions. Never rename one.

## Checkpoint store

Stores checkpoints in KurrentDB itself (namespace `Continuum.Orleans.Hosting`):

```csharp
builder.AddKurrentDBCheckpointStore("kurrentdb");
```

Each checkpoint has its own stream, `checkpoint-{sourceConnectionName}/{subscriptionName}/{partitionId}`. [Continuum.Streaming.Orleans.Azure.Storage](https://github.com/zbarrier/Continuum/blob/main/src/Streaming.Orleans.Azure.Storage/README.md) stores them in Azure Table Storage instead.

How often a checkpoint is saved is set with `KurrentDBCheckpointMonitorOptions`:

| Option | Default | Description |
| --- | --- | --- |
| `MaxEventsBeforeCommit` | 10,000 | Saves a checkpoint after this many events. |
| `MaxTimeBeforeCommit` | 20 seconds | Saves a checkpoint after this much time. It is checked when events or checkpoint messages arrive, not on a timer. |
| `KurrentDBCheckpointInterval` | 480 | The interval at which KurrentDB reports a checkpoint to a filtered subscription. |

## Stream names

`DefaultKurrentDBStreamNameParser` reads the names Continuum gives its streams, splitting at the first `-`:

| Stream name | Category | Tenant ID | Key |
| --- | --- | --- | --- |
| `order-123` | `order` | none | `123` |
| `order-acme\|123` | `order` | `acme` | `123` |

For a connection whose streams are named differently, [register your own parser](https://github.com/zbarrier/Continuum/blob/main/src/Streaming/README.md#register-a-stream-name-parser).

## Partial transactions

A catch-up subscription delivers the events of a transaction together. A filter, or a stream that holds only some of the events, can let through only part of one. `PartialTransactionHandling` decides what happens then:

| Value | Effect |
| --- | --- |
| `Halt` (default) | Stops the subscription and logs a critical error. The checkpoint doesn't move. |
| `DeliverAndWarn` | Delivers the events that were read and logs a warning. |
| `Deliver` | Delivers the events that were read and logs at debug level. |

The events that were read are never dropped.

## Native AOT

The library is AOT-compatible, but Orleans itself doesn't yet support Native AOT at runtime.
