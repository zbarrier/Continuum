namespace Continuum.Orleans.Events;

/// <summary>
///     A grain's confirmed history: its latest snapshot, if there is one, and the confirmed events after it.
/// </summary>
/// <typeparam name="TState">The grain's state type.</typeparam>
/// <typeparam name="TEventBase">The base type of the grain's events.</typeparam>
/// <param name="Snapshot">
///     The state at <paramref name="FromVersion"/>, or <see langword="null"/> when the history does not start from a
///     snapshot. It is shared with later queries, so it must not be changed.
/// </param>
/// <param name="FromVersion">
///     The version before the first event in <paramref name="Events"/>: the snapshot's version, or 0 without a snapshot.
///     It is only above 0 without a snapshot when the grain has <see cref="LoadMostRecentEventsOnlyAttribute" />.
/// </param>
/// <param name="Events">The confirmed events after <paramref name="FromVersion"/>, oldest first.</param>
public sealed record ConfirmedHistory<TState, TEventBase>(TState? Snapshot, int FromVersion, IReadOnlyList<TEventBase> Events)
    where TState : class
    where TEventBase : class
{
    /// <summary>Gets the grain's version that the history reaches.</summary>
    public int Version => FromVersion + Events.Count;
}

/// <summary>
///     Implemented by a journaled grain that can answer queries from the events kept by
///     <see cref="KeepConfirmedEventsAttribute" />.
/// </summary>
/// <typeparam name="TState">The grain's state type.</typeparam>
/// <typeparam name="TEventBase">The base type of the grain's events.</typeparam>
public interface IConfirmedHistoryHost<TState, TEventBase>
    where TState : class
    where TEventBase : class
{
    /// <summary>
    ///     Called once by the log view adaptor, before the grain's log is read, when the grain keeps its confirmed events.
    /// </summary>
    /// <param name="source">Gets the grain's current confirmed history from memory.</param>
    void SetConfirmedHistorySource(Func<ConfirmedHistory<TState, TEventBase>> source);
}
