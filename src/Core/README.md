# Continuum.Core

The host-independent core of Continuum: type mapping with a registration source generator, GUID providers, and the stream name, event metadata and error abstractions the other packages share.

## Install

```
dotnet add package Continuum.Core
```

The other Continuum packages bring it in, so you rarely need to install it yourself. The source generator and its analyzers are included in the package and need the .NET 10 SDK or later.

## Type mapping

Stored events and messages are identified by a name you choose, not by their .NET type name, so classes can be renamed and moved freely. Give each type a name with an attribute (namespace `Continuum.TypeMapping`):

```csharp
[DomainEventType("counter-incremented-v1")]
public sealed record CounterIncremented(int By);
```

| Attribute | Used for |
| --- | --- |
| `[CommandType]` | Commands |
| `[DomainEventType]` | Domain events |
| `[IntegrationEventType]` | Integration events |
| `[SnapshotType]` | Snapshots |
| `[MetadataType]` | Metadata |

Never change a name once data has been stored with it: existing data can no longer be read.

The source generator registers the attributed classes and records of every project at compile time. Nothing is scanned with reflection, so type mapping works with trimming and Native AOT.

Register a type mapper under a key (namespace `Continuum.Hosting`):

```csharp
builder.AddDefaultTypeMapAttributeMappers("kurrentdb", TypeMapKinds.DomainEvent | TypeMapKinds.Metadata);
```

Continuum's storage and streaming providers use the mapper registered under their name or configured key. To use one yourself, resolve it by the same key:

```csharp
var mapper = services.GetRequiredKeyedService<ITypeMapper>("kurrentdb");

mapper.GetTypeName<CounterIncremented>();   // "counter-incremented-v1"
mapper.GetType("counter-incremented-v1");   // typeof(CounterIncremented)
```

A type or name that isn't mapped throws a `TypeMappingNotFoundException`; `TryGetTypeName` and `TryGetType` return `false` instead.

### Diagnostics

| Rule | Severity | Reported when |
| --- | --- | --- |
| `CTM001` | Warning | A type-mapped type in a library isn't public, so it is only registered once the library is loaded. |
| `CTM002` | Warning | The project has a `JsonSerializerContext`, but a type-mapped type isn't listed on one with `[JsonSerializable]`. It can't be serialized under Native AOT. |
| `CTM003` | Error | The generated registration code can't access the type, for example because it is a private nested class. |
| `CTM004` | Warning | The type is generic or static, so it isn't registered. |
| `CTM005` | Error | More than one type uses the same name. |

## GUID providers

`GuidProvider` (namespace `Continuum.Guids`) is a base class for creating identifiers, so the kind of GUID can be chosen in one place:

| Provider | Creates |
| --- | --- |
| `NewIdGuidProvider` | Sequential version 8 GUIDs with a 100 ns timestamp, from [Continuum.NewId](https://github.com/zbarrier/Continuum/blob/main/src/NewId/README.md) |
| `Version7GuidProvider` | Version 7 GUIDs with a millisecond timestamp |
| `Version4GuidProvider` | Random version 4 GUIDs, without a timestamp |

```csharp
GuidProvider ids = new NewIdGuidProvider();

var id = ids.NewGuid();
ids.TryGetTimestamp(id, out var createdAt);
```

Choose one provider for each kind of identifier and keep it: different kinds don't sort together, and a timestamp can only be read by the kind of provider that created it. The package doesn't register a provider for you.

## Stream names

`IStreamName` (namespace `Continuum.Streams`) describes the parts of a stream name: its category, optional tenant ID and key. `IStreamNameParser` turns the text into one. The KurrentDB packages have a default parser; register your own for a connection whose streams are named differently:

```csharp
builder.AddStreamNameParser<MyStreamNameParser>("orders");
```

## Event metadata

`IEventMetadata` (namespace `Continuum.Events`) is the metadata stored with an event: a read-only dictionary of strings, along with its trace context, correlation and causation IDs, transaction and stream targets. Names that start with `$` are reserved. `EventMetadata` in [Continuum.Core.Orleans](https://github.com/zbarrier/Continuum/blob/main/src/Core.Orleans/README.md) implements it.

`EventCause` is why an event was produced: the `CorrelationId` of its business process, and as `CausationId` the ID of the event it reacts to. See [Following a business process](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#following-a-business-process).

## Errors

`ContinuumErrorCodes.OptimisticConcurrencyConflict` (namespace `Continuum.Errors`) is the code of the error returned when a stream was changed by someone else. Check for it to tell a conflict, which can be retried, from other errors.

## Native AOT

The library is AOT-compatible.
