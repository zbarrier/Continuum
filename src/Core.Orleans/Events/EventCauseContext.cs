using Continuum.Events;

using Orleans.Runtime;

namespace Continuum.Orleans.Events;

/// <summary>
///     The <see cref="EventCause" /> recorded on events produced by the current call and the grain calls it makes.
/// </summary>
/// <remarks>
///     It is carried in the Orleans <see cref="RequestContext" />, so it follows grain calls from one silo to another
///     and from a client to a silo.
/// </remarks>
public static class EventCauseContext
{
    private const string CorrelationIdKey = "Continuum.CorrelationId";
    private const string CausationIdKey = "Continuum.CausationId";

    /// <summary>
    ///     Gets the current cause, or <see langword="null" /> when no process has begun.
    /// </summary>
    public static EventCause? Current => RequestContext.Get(CorrelationIdKey) is string { Length: > 0 } correlationId
        ? new EventCause(correlationId, RequestContext.Get(CausationIdKey) as string)
        : null;

    /// <summary>
    ///     Makes a cause current until the returned scope is disposed, which restores the previous one.
    /// </summary>
    /// <param name="cause">
    ///     The cause. Pass <see cref="EventCause.NewProcess" /> to have several grain calls share one new process.
    /// </param>
    /// <returns>The scope. Dispose it in the method that called this, for example with a <c>using</c> declaration.</returns>
    public static IDisposable Begin(EventCause cause)
    {
        ArgumentNullException.ThrowIfNull(cause);
        var scope = new Scope(Current);
        SetCurrent(cause);
        return scope;
    }

    /// <summary>
    ///     Begins a new process if there is no current cause.
    /// </summary>
    public static void EnsureStarted()
    {
        if (RequestContext.Get(CorrelationIdKey) is not string { Length: > 0 })
        {
            SetCurrent(EventCause.NewProcess());
        }
    }

    private static void SetCurrent(EventCause? cause)
    {
        Set(CorrelationIdKey, cause?.CorrelationId);
        Set(CausationIdKey, cause?.CausationId);
    }

    private static void Set(string key, string? value)
    {
        if (value is null)
        {
            RequestContext.Remove(key);
        }
        else
        {
            RequestContext.Set(key, value);
        }
    }

    private sealed class Scope(EventCause? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                SetCurrent(previous);
            }
        }
    }
}
