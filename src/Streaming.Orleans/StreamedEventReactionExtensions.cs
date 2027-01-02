using Continuum.Orleans.Events;

namespace Continuum.Streaming.Orleans;

/// <summary>
///     Links the grain calls made in reaction to a streamed event to that event.
/// </summary>
public static class StreamedEventReactionExtensions
{
    /// <summary>
    ///     Makes a streamed event the cause of every event produced until the returned scope is disposed, including by the
    ///     grains called in the meantime.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Call it at the start of a handler: <c>using var reaction = streamedEvent.BeginReaction();</c>. Without it,
    ///         the events produced belong to a new, unrelated process.
    ///     </para>
    ///     <para>
    ///         For one grain call that reacts to several events, pass each event's
    ///         <see cref="IStreamedEventCauseExtensions.ToCause" /> with the command instead.
    ///     </para>
    /// </remarks>
    /// <param name="streamedEvent">The event being reacted to.</param>
    /// <returns>The scope, which restores the previous cause when disposed.</returns>
    public static IDisposable BeginReaction(this IStreamedEvent<object> streamedEvent) => EventCauseContext.Begin(streamedEvent.ToCause());
}
