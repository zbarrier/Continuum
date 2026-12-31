namespace Continuum.Orleans.Events;

/// <summary>
///     Makes an event-sourced grain save a snapshot of its state every so many events, so activation reads the snapshot
///     and the events after it instead of the whole log. Without this attribute a grain never uses snapshots.
/// </summary>
/// <remarks>
///     <para>
///         Most grains should not use snapshots: reading up to a few thousand events is fast, and a snapshot adds a
///         second store and a <see cref="Version"/> to maintain. Use this only for a grain whose log grows very long and
///         whose state needs all of it. When the state only needs its latest events, use
///         <see cref="LoadMostRecentEventsOnlyAttribute" /> instead; the two cannot be combined.
///     </para>
///     <para>
///         The snapshot is stored with the grain's Orleans grain storage provider: the one named by
///         <c>[StorageProvider]</c>, or the default. The log is still the source of truth, so a snapshot that is missing
///         or cannot be read or saved never stops the grain; it reads more events instead.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = false)]
public sealed class SnapshotEveryAttribute : Attribute
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SnapshotEveryAttribute" /> class.
    /// </summary>
    /// <param name="eventCount">
    ///     The number of events after the last snapshot at which the next one is saved; at least 1. Events saved together
    ///     are never split, so a snapshot can be saved slightly later than this.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="eventCount"/> is less than 1.</exception>
    public SnapshotEveryAttribute(int eventCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(eventCount, 1);
        EventCount = eventCount;
    }

    /// <summary>Gets the number of events after the last snapshot at which the next one is saved.</summary>
    public int EventCount { get; }

    /// <summary>
    ///     Gets or sets the version of the snapshotted state; 1 by default. Increase it whenever the state class or its
    ///     event handlers change, so snapshots built by the old code are ignored and the state is rebuilt from the log.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int Version
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    } = 1;
}
