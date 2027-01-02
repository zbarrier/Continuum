# Continuum.Streaming

Provider-neutral abstractions for consuming event streams in Continuum. Storage- and host-specific implementations (for example the Orleans and KurrentDB streaming packages) build on these types.

## Install

```
dotnet add package Continuum.Streaming
```

## Abstractions

| Type | Purpose |
| --- | --- |
| `IStreamedEvent<T>` | An event delivered from a stream, with its id, type, stream name, version, cursor, timestamp and metadata. |
| `IEventMetadata` | In `Continuum.Core`. Read-only string metadata attached to a streamed event, with typed accessors for tracing, correlation and causation IDs, and transaction information. Names starting with `$` are reserved. |
| `IStreamedEventCursor` | Where an event was delivered from: topic, partition and sequence position. |
| `ICheckpointStore<TStreamPosition>` | Loads and stores the last processed position of a subscription. |
| `CheckpointKey` | Identifies a checkpoint by source connection, subscription and partition. |
| `IStreamSubscription` | A named subscription. |

## Link a reaction to its event

`streamedEvent.ToCause()` returns the `EventCause` to record on events produced in reaction to a streamed event: the same correlation ID, with the event's own ID as the causation ID. See [Following a business process](https://github.com/zbarrier/Continuum/blob/main/src/EventSourcing.Orleans/README.md#following-a-business-process).

## Register a stream name parser

Parsers are registered as keyed services so each connection can use its own naming convention:

```csharp
builder.AddStreamNameParser<MyStreamNameParser>("orders");
```
