# Continuum.Streaming.Orleans.Azure.Storage

Azure Table Storage checkpoint store for Continuum streaming subscriptions. A checkpoint is the position a subscription resumes from after a restart.

## Install

```
dotnet add package Continuum.Streaming.Orleans.Azure.Storage
```

## Use

Register a keyed `TableServiceClient`, then the checkpoint store under the same name (namespace `Continuum.Orleans.Hosting`):

```csharp
builder.Services.AddKeyedSingleton("checkpoints",
	new TableServiceClient(new Uri("https://myaccount.table.core.windows.net"), new DefaultAzureCredential()));

builder.AddAzureTableCheckpointStore<ulong>("checkpoints");
```

`DefaultAzureCredential` is in the `Azure.Identity` package. .NET Aspire's Azure Tables client integration can register the keyed client instead.

The type argument is the subscription's position type; KurrentDB subscriptions use `ulong`.

Then set `CheckpointConnectionName` to `"checkpoints"` in the options of the subscriptions that should use the store. To use it for every subscription that doesn't choose one, register it as the default:

```csharp
builder.AddAzureTableCheckpointStoreAsDefault<ulong>("checkpoints");
```

A store registered for a KurrentDB connection itself still takes precedence over the default. See the checkpoint sections of the [stream provider](https://github.com/zbarrier/Continuum/blob/main/src/Streaming.Orleans.KurrentDB.StreamProvider/README.md#checkpoints) and the [self-hosted subscriptions](https://github.com/zbarrier/Continuum/blob/main/src/Streaming.Orleans.KurrentDB.SelfHostedSubscriptions/README.md#checkpoint-store).

[CosmosDB subscriptions](https://github.com/zbarrier/Continuum/blob/main/src/Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions/README.md) don't use a checkpoint store: they keep their position in a lease container.

## How checkpoints are stored

| Part | Value |
| --- | --- |
| Table | `Checkpoints`, created on first use |
| Partition key | `{sourceConnectionName}\|{subscriptionName}` |
| Row key | Partition ID |

- A checkpoint only moves forward. Writes use optimistic concurrency, so an older position never replaces a newer one.
- Connection and subscription names are part of the key. Never rename them: a renamed subscription doesn't find its checkpoint.

## Native AOT

The library is AOT-compatible, but Orleans itself doesn't yet support Native AOT at runtime.
