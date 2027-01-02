# Continuum.Orleans.KurrentDB

[KurrentDB](https://www.kurrent.io/) building blocks shared by Continuum's [Microsoft Orleans](https://learn.microsoft.com/dotnet/orleans/) providers: credential options, the storage exception, stream names and the event metadata format.

## Install

```
dotnet add package Continuum.Orleans.KurrentDB
```

The providers bring it in, so you rarely need to install it yourself:

- [Continuum.EventSourcing.Orleans.KurrentDB](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans.KurrentDB/README.md) for event-sourced grains
- [Continuum.Persistence.Orleans.KurrentDB](https://github.com/zbarrier/Continuum/blob/main/src/Persistence.Orleans.KurrentDB/README.md) for grain state
- [Continuum.Streaming.Orleans.KurrentDB.StreamProvider](https://github.com/zbarrier/Continuum/blob/main/src/Streaming.Orleans.KurrentDB.StreamProvider/README.md) and [Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions](https://github.com/zbarrier/Continuum/blob/main/src/Streaming.Orleans.KurrentDB.SelfHostedSubscriptions/README.md) for subscriptions

## Credentials

By default the providers use the credentials of their `KurrentDBClient`. To use others for a provider's operations, set the `Credentials` of its options, a `KurrentDBCredentialsOptions`:

| Option | Default | Description |
| --- | --- | --- |
| `UseDefault` | `true` | Uses the credentials of the `KurrentDBClient`. Set it to `false` to use the ones below. |
| `Username`, `Password` | none | The user to sign in as. |
| `AuthToken` | none | A bearer token. Used instead of the user name and password when both are set. |

Keep passwords and tokens in a secret store, not in appsettings.

## Storage exception

A failed KurrentDB storage operation throws a `KurrentDBStorageException`. Unlike the KurrentDB client's own exceptions, Orleans can send it to other silos and clients. The storage providers register everything it needs; a client that calls the grains can do the same with `services.AddKurrentDBExceptionSerialization()`.

## Stream names

`KurrentDBStreamName.Format` creates the stream name of a grain from its category and Orleans key:

```csharp
KurrentDBStreamName.Format("order", "123");        // "order-123"
KurrentDBStreamName.Format("order", "acme|123");   // "order-acme|123", for a grain of tenant "acme"
```

A category can't contain `-`, `|` or `:`.

## Event metadata

`KurrentDBEventMetadataCodec` reads and writes the metadata Continuum stores with each event as JSON. Use it when your own code reads or appends events next to Continuum's. The names it uses for transactions are described under [transaction metadata](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans.KurrentDB/README.md#transaction-metadata), and those for business processes under [correlation and causation IDs](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans.KurrentDB/README.md#correlation-and-causation-ids).

## Native AOT

The library is AOT-compatible, but Orleans itself doesn't yet support Native AOT at runtime.
