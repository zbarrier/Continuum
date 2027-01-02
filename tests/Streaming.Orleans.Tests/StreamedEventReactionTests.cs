using Continuum.Events;
using Continuum.Orleans.Events;
using Continuum.Orleans.Streams;

namespace Continuum.Streaming.Orleans.Tests;

public class StreamedEventReactionTests
{
    [Fact]
    public void ToCause_Continues_The_Events_Process_And_Names_The_Event_As_The_Cause()
    {
        var streamedEvent = Event(EventMetadata.Create(null, null, null, null, null, null, null, correlationId: "process-1", causationId: "earlier-event"));

        Assert.Equal(new EventCause("process-1", streamedEvent.EventId.ToString()), streamedEvent.ToCause());
    }

    [Fact]
    public void ToCause_Begins_A_Process_With_An_Event_That_Has_None()
    {
        var streamedEvent = Event(metadata: null);
        var eventId = streamedEvent.EventId.ToString();

        Assert.Equal(new EventCause(eventId, eventId), streamedEvent.ToCause());
    }

    [Fact]
    public void BeginReaction_Is_Current_Until_Disposed()
    {
        var previous = new EventCause("other-process");
        using var outer = EventCauseContext.Begin(previous);
        var streamedEvent = Event(EventMetadata.Create(null, null, null, null, null, null, null, correlationId: "process-1"));

        using (streamedEvent.BeginReaction())
        {
            Assert.Equal(streamedEvent.ToCause(), EventCauseContext.Current);
        }

        Assert.Equal(previous, EventCauseContext.Current);
    }

    private static IStreamedEvent<object> Event(EventMetadata? metadata) => new StreamedEvent<object>(
        Guid.CreateVersion7(), "Tests.Payload", new StreamName("counted-1", "counted", null, "1"), 0,
        new StreamedEventCursor("store", "orders", "1", 1, 0), DateTime.UtcNow, "payload", metadata);
}
