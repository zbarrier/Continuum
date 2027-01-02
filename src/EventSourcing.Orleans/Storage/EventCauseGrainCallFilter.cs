using Continuum.Orleans.Events;

using Orleans.CodeGeneration;
using Orleans.Runtime;

namespace Continuum.EventSourcing.Orleans;

/// <summary>
///     Begins a new business process for a grain call that does not belong to one, such as a command sent by a client, so
///     that every event the call leads to shares a correlation ID. Read-only calls do not begin one, since they produce no
///     events, but they pass on the process they were called in.
/// </summary>
internal sealed class EventCauseGrainCallFilter : IIncomingGrainCallFilter
{
    // Async so that a process begun here ends with the call instead of leaking into whatever runs next.
    /// <inheritdoc />
    public async Task Invoke(IIncomingGrainCallContext context)
    {
        if (!context.TargetId.IsSystemTarget() && !IsReadOnly(context))
        {
            EventCauseContext.EnsureStarted();
        }
        await context.Invoke();
    }

    private static bool IsReadOnly(IIncomingGrainCallContext context)
        => context.Request is IRequest request && (request.Options & InvokeMethodOptions.ReadOnly) != 0;
}
