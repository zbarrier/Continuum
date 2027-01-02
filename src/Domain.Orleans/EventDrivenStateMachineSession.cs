using System.Collections.ObjectModel;

using Continuum.Events;
using Continuum.Orleans.Events;

using Orleans.Serialization;

namespace Continuum.Domain.Orleans;

/// <summary>A session over a copy of an <see cref="EventDrivenStateMachineState{TState, TEventBase, TStatus, TCommand}"/> that tracks uncommitted events.</summary>
/// <typeparam name="TState">The state type.</typeparam>
/// <typeparam name="TEventBase">The base type of events applied to the state.</typeparam>
/// <typeparam name="TStatus">The state machine status type.</typeparam>
/// <typeparam name="TCommand">The state machine trigger type.</typeparam>
public sealed class EventDrivenStateMachineSession<TState, TEventBase, TStatus, TCommand> :
    IStateMachineStreamTransaction<TState, TEventBase, TStatus, TCommand>
    where TState : EventDrivenStateMachineState<TState, TEventBase, TStatus, TCommand>, new()
    where TEventBase : class
    where TStatus : notnull
    where TCommand : notnull
{
    private readonly DeepCopier<TState> _deepCopier;
    private readonly List<TEventBase> _uncommittedEvents = new();
    private readonly List<EventCause?> _causes = new();
    private readonly ReadOnlyCollection<TEventBase> _uncommittedEventsView;

    /// <summary>Initializes a new instance of the <see cref="EventDrivenStateMachineSession{TState, TEventBase, TStatus, TCommand}"/> class.</summary>
    /// <param name="deepCopier">The copier used to isolate the session state from the source state.</param>
    /// <param name="state">The state to copy into the session.</param>
    public EventDrivenStateMachineSession(DeepCopier<TState> deepCopier, TState state)
    {
        _deepCopier = deepCopier;
        _uncommittedEventsView = _uncommittedEvents.AsReadOnly();

        State = CopyState(state);
    }

    /// <inheritdoc/>
    public TState State { get; private set; }

    /// <inheritdoc/>
    public IReadOnlyList<TEventBase> UncommittedEvents => _uncommittedEventsView;

    /// <summary>Gets each uncommitted event's cause, in the same order as <see cref="UncommittedEvents"/>.</summary>
    internal IReadOnlyList<EventCause?> Causes => _causes;

    /// <inheritdoc/>
    public void Apply<TEvent>(TEvent evt) where TEvent : TEventBase
    {
        Record(evt, EventCauseContext.Current);
        State.When(evt);
    }

    /// <inheritdoc/>
    public void Apply<TEvent>(TEvent evt, EventCause cause) where TEvent : TEventBase
    {
        ArgumentNullException.ThrowIfNull(cause);
        Record(evt, cause);
        State.When(evt);
    }

    /// <inheritdoc/>
    public (TState PreviousState, TState CurrentState) Evolve<TEvent>(TEvent evt)
        where TEvent : TEventBase
    {
        Record(evt, EventCauseContext.Current);
        var previousState = CopyState(State);
        State.When(evt);
        return (previousState, State);
    }

    private void Record(TEventBase evt, EventCause? cause)
    {
        _uncommittedEvents.Add(evt);
        _causes.Add(cause);
    }

    private TState CopyState(TState state) =>
        _deepCopier.Copy(state) ?? throw new InvalidOperationException($"Deep copy of {typeof(TState).Name} returned null.");

    /// <inheritdoc/>
    // Intentionally empty: sessions hold no unmanaged resources; kept so callers use 'using' if cleanup is added later.
    public void Dispose() { }
}
