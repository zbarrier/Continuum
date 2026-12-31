namespace Continuum.Orleans.Events;

/// <summary>
///     Makes an event-sourced grain load only its most recent events when it activates, instead of its whole log, for
///     grains whose log grows forever but whose state only needs its latest events (for example, a per-tenant number
///     generator).
/// </summary>
/// <remarks>
///     <para>
///         The grain starts from a new state and applies only the most recent <see cref="Count"/> events. A grain that
///         is already active and falls more than <see cref="Count"/> events behind its log starts again the same way.
///     </para>
///     <para>
///         The grain never uses snapshots, so this cannot be combined with <see cref="SnapshotEveryAttribute" />:
///         analyzer <c>CES001</c> reports it as an error, and such a grain fails to activate.
///     </para>
///     <para>
///         The grain's version is always the log's real version, so appends, expected-version checks and multi-stream
///         transactions are unaffected. Older events stay in the log and can still be read on demand.
///     </para>
///     <para>
///         The state must be designed for it: applying only the most recent <see cref="Count"/> events must build the
///         state the grain needs, so it must not depend on older events (such as one that created the grain). A state
///         that keeps something from each event should also keep it only for its most recent <see cref="Count"/>
///         events, so a long-lived activation holds the same state a fresh activation would load.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
public sealed class LoadMostRecentEventsOnlyAttribute : Attribute
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="LoadMostRecentEventsOnlyAttribute" /> class.
    /// </summary>
    /// <param name="count">The number of most recent events to load; at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1.</exception>
    public LoadMostRecentEventsOnlyAttribute(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        Count = count;
    }

    /// <summary>Gets the number of most recent events the grain loads.</summary>
    public int Count { get; }
}
