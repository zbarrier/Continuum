using Continuum.Events;
using Continuum.Orleans.Events;
using Continuum.Serialization.Orleans;
using Continuum.TypeMapping;
using Continuum.Orleans.Streams;

namespace Continuum.Streaming.Orleans.Tests;

/// <summary>
///     Verifies that streamed events held in grain state survive the System.Text.Json state serializer, with the
///     payload type restored through the type mapper.
/// </summary>
public class StreamedEventJsonStorageTests
{
    private static readonly TypeMappedJsonGrainStorageSerializer Serializer = CreateSerializer();

    [Fact]
    public void Round_Trips_Event_Payload_And_Metadata()
    {
        var transactionId = Guid.CreateVersion7();
        var metadata = EventMetadata.Create(
            [new("tenant", "acme")], "trace-1", "span-1", new TransactionInfo(transactionId, 3, 2, 1), null, null, null,
            correlationId: "process-1", causationId: "event-1");
        var original = Event(metadata);

        var restored = RoundTrip(new Holder { Event = original }).Event!;

        Assert.Equal(original.EventId, restored.EventId);
        Assert.Equal(original.StreamName, restored.StreamName);
        Assert.Equal(original.Cursor, restored.Cursor);
        Assert.Equal(original.Timestamp, restored.Timestamp);
        Assert.Equal("payload", Assert.IsType<Payload>(restored.Event).Text);
        Assert.Equal("acme", restored.Metadata.GetValueOrDefault("tenant"));
        Assert.Equal("trace-1", restored.Metadata.TraceId);
        Assert.Equal("span-1", restored.Metadata.SpanId);
        Assert.Equal("process-1", restored.Metadata.CorrelationId);
        Assert.Equal("event-1", restored.Metadata.CausationId);
        Assert.Equal(transactionId, restored.Metadata.TransactionId);
        Assert.Equal(3, restored.Metadata.TransactionSize);
        Assert.Equal(2, restored.Metadata.TransactionPartitionSize);
        Assert.Equal(1, restored.Metadata.TransactionPartitionIndex);
    }

    [Fact]
    public void Round_Trips_Empty_Metadata_And_Null_Event()
    {
        Assert.Empty(RoundTrip(new Holder { Event = Event(null) }).Event!.Metadata);
        Assert.Null(RoundTrip(new Holder()).Event);
    }

    private static Holder RoundTrip(Holder holder) => Serializer.Deserialize<Holder>(Serializer.Serialize(holder));

    private static StreamedEvent<object> Event(EventMetadata? metadata) =>
        new(Guid.CreateVersion7(), "Tests.Payload", new StreamName("counted-1", "counted", null, "1"), 0,
            new StreamedEventCursor("store", "orders", "1", 1, 0), DateTime.UtcNow, new Payload("payload"), metadata);

    private static TypeMappedJsonGrainStorageSerializer CreateSerializer()
    {
        var mapper = new DefaultTypeMapAttributeMapper();
        mapper.AddType(typeof(Payload), "Tests.Payload");
        mapper.Freeze();

        var options = new System.Text.Json.JsonSerializerOptions(TypeMappedJsonGrainStorageSerializer.DefaultOptions);
        options.Converters.Add(new StreamedEventJsonConverter(mapper));
        return new TypeMappedJsonGrainStorageSerializer(options);
    }

    public sealed class Holder
    {
        public IStreamedEvent<object>? Event { get; set; }
    }

    public sealed record Payload(string Text);
}
