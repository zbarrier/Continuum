using Continuum.Events;

namespace Continuum.Streaming;

/// <summary>
/// Links reactions to the streamed events they react to.
/// </summary>
public static class IStreamedEventCauseExtensions
{
    /// <summary>
    /// Gets the cause to record on events produced in reaction to this event: they continue its business process, and
    /// this event is what caused them.
    /// </summary>
    /// <remarks>
    /// An event without a correlation ID, such as one written by another application, begins the process itself, so
    /// every reaction to it still shares one correlation ID.
    /// </remarks>
    /// <param name="streamedEvent">The event being reacted to.</param>
    /// <returns>The cause.</returns>
    public static EventCause ToCause(this IStreamedEvent<object> streamedEvent)
    {
        ArgumentNullException.ThrowIfNull(streamedEvent);
        var eventId = streamedEvent.EventId.ToString();
        return new EventCause(streamedEvent.Metadata.CorrelationId is { Length: > 0 } correlationId ? correlationId : eventId, eventId);
    }
}
