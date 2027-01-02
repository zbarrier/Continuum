# Continuum.Core.Orleans

[Microsoft Orleans](https://learn.microsoft.com/dotnet/orleans/) building blocks shared by the other Continuum packages: event sourcing attributes and their analyzer, event metadata, the type-mapped JSON grain storage serializer and tenant keys.

## Install

```
dotnet add package Continuum.Core.Orleans
```

The other Continuum packages for Orleans bring it in, so you rarely need to install it yourself.

## Event sourcing attributes

These attributes (namespace `Continuum.Orleans.Events`) change how an event-sourced grain loads its events. Most grains need none of them.

| Attribute | Effect |
| --- | --- |
| [`[LoadMostRecentEventsOnly(count)]`](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#loading-only-the-most-recent-events) | Builds the state from the grain's last `count` events instead of all of them. |
| [`[SnapshotEvery(eventCount)]`](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#snapshots) | Saves a snapshot of the state every `eventCount` events. Increase its `Version` whenever the state or its event handlers change. |
| [`[KeepConfirmedEvents]`](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#keeping-confirmed-events-in-memory) | Keeps the confirmed events in memory, so queries can use them without reading storage. |

```csharp
[SnapshotEvery(1000, Version = 2)]
public sealed class LedgerGrain : EventDrivenGrain<LedgerState, LedgerEvent> { }
```

The included analyzer reports `CES001`, an error, when a grain has both `[LoadMostRecentEventsOnly]` and `[SnapshotEvery]`. It needs the .NET 10 SDK or later.

## Stream targets

A stream target is an additional grain whose stream receives an event, such as a read model. Grains based on [Continuum.Domain.Orleans](https://github.com/zbarrier/Continuum/blob/main/src/Domain.Orleans/README.md) set them by overriding `GetStreamTargets`:

- `StreamTarget.Transaction(grainId)` sends the grain every event of the transaction, applied at once.
- `StreamTarget.Event(grainId)` sends the grain only the events that name it.

Targets must belong to the same tenant as the grain that appends the event. Their number isn't limited, but each one is stored in the event's metadata and adds a delivery, so the cost grows with every target.

## Event causes

`EventCauseContext` (namespace `Continuum.Orleans.Events`) holds the correlation and causation IDs recorded on the events of the current call and the grains it calls. Grain calls begin a process by themselves, except `[ReadOnly]` ones. Call `Begin` to have several calls share one:

```csharp
using (EventCauseContext.Begin(EventCause.NewProcess()))
{
    await order.SubmitAsync();
    await invoice.CreateAsync();
}
```

See [Following a business process](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#following-a-business-process).

## Grain storage serializer

`TypeMappedJsonGrainStorageSerializer` stores JSON and names types with a [type mapper](https://github.com/zbarrier/Continuum/blob/main/src/Core/README.md#type-mapping) instead of their .NET type name. Register it under the same key as the storage provider that uses it (namespace `Continuum.Hosting.Orleans`):

```csharp
builder.AddDefaultTypeMapAttributeMappers("kurrentdb", TypeMapKinds.DomainEvent | TypeMapKinds.Metadata);
builder.AddTypeMappedJsonGrainStorageSerializer("kurrentdb", requireStoredType: true);
```

| Parameter | Default | Description |
| --- | --- | --- |
| `requireStoredType` | `false` | Fails when stored data doesn't name its type. Use `true` for event storage and `false` for grain state storage. |
| `includeDefaultConverters` | `true` | Adds Continuum's own JSON converters. |
| `typeInfoResolver` | none | Source-generated JSON metadata. Required for Native AOT. |
| `converters` | none | Your own JSON converters. |

## Tenant keys

`TenantKey` (namespace `Continuum.Orleans.Tenancy`) creates and splits grain keys of the form `{TenantId}|{Key}`:

```csharp
var key = TenantKey.Create("acme", "123");   // "acme|123"

TenantKey.Split(key, out var tenantId, out var keyWithinTenant);
```

The format is the one [Orleans.Multitenant](https://github.com/Applicita/Orleans.Multitenant) uses. Continuum works with that package without referencing it, so add it yourself if you want it to keep tenants apart. Tenant IDs and keys can't be empty or contain `|`.

## Native AOT

The library is AOT-compatible, but Orleans itself doesn't yet support Native AOT at runtime.
