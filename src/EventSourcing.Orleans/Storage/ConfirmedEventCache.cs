using Continuum.Orleans.Events;

using Orleans.Serialization;

namespace Continuum.EventSourcing.Orleans;

/// <summary>
///     The confirmed events of a grain with <see cref="KeepConfirmedEventsAttribute" />, and the snapshot they follow.
/// </summary>
/// <param name="maxCount">The number of most recent events to keep, or <see langword="null"/> to keep them all.</param>
/// <param name="snapshotCopier">Copies snapshots; only needed for a grain that uses them.</param>
internal sealed class ConfirmedEventCache<TLogView, TLogEntry>(int? maxCount, DeepCopier<TLogView>? snapshotCopier)
    where TLogView : class, new()
    where TLogEntry : class
{
    private readonly List<TLogEntry> _entries = [];
    private TLogView? _snapshot;
    private int _fromVersion;

    /// <summary>Adds entries that follow the last one kept.</summary>
    public void Add(IReadOnlyList<TLogEntry> entries)
    {
        _entries.AddRange(entries);
        if (_entries.Count > maxCount)
        {
            var excess = _entries.Count - maxCount.Value;
            _entries.RemoveRange(0, excess);
            _fromVersion += excess;
        }
    }

    /// <summary>Drops everything kept and starts after <paramref name="version"/>, without a snapshot.</summary>
    public void StartFrom(int version)
    {
        _entries.Clear();
        _snapshot = null;
        _fromVersion = version;
    }

    /// <summary>
    ///     Drops everything kept and starts from a copy of <paramref name="view"/>, which later events would change.
    /// </summary>
    public void StartFromSnapshot(TLogView view, int version)
    {
        var snapshot = snapshotCopier!.Copy(view);
        StartFrom(version);
        _snapshot = snapshot;
    }

    /// <summary>Gets the snapshot and the entries after it. Entries added later do not change the result.</summary>
    public ConfirmedHistory<TLogView, TLogEntry> GetHistory() => new(_snapshot, _fromVersion, _entries.ToArray());

    /// <summary>
    ///     Gets the entries that move the log from one version to another, or <see langword="null"/> when not all of them
    ///     are kept.
    /// </summary>
    public IReadOnlyList<TLogEntry>? Find(int fromVersion, int toVersion)
        => fromVersion >= _fromVersion && toVersion >= fromVersion && toVersion <= _fromVersion + _entries.Count
            ? _entries.GetRange(fromVersion - _fromVersion, toVersion - fromVersion)
            : null;
}
