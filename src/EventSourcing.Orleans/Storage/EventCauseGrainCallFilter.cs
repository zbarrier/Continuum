using Continuum.Orleans.Events;

using Orleans.Runtime;

namespace Continuum.EventSourcing.Orleans;

/// <summary>
///     Begins a new business process for a grain call that does not belong to one, such as a command sent by a client, so
///     that every event the call leads to shares a correlation ID.
/// </summary>
internal sealed class EventCauseGrainCallFilter : IIncomingGrainCallFilter
{
    // Async so that a process begun here ends with the call instead of leaking into whatever runs next.
    /// <inheritdoc />
    public async Task Invoke(IIncomingGrainCallContext context)
    {
        if (!context.TargetId.IsSystemTarget())
        {
            EventCauseContext.EnsureStarted();
        }
        await context.Invoke();
    }
}
