using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using System.Runtime.Serialization;
using System.Text.Json.Serialization;

namespace Continuum.Streaming.Orleans;

/// <summary>
/// The highest position applied by a projection, per source connection, topic and partition.
/// </summary>
/// <remarks>
/// <para>
///     Sequence numbers are only ordered within a partition of a topic on one source connection, so one watermark is
///     kept for each. Every event is delivered from exactly one partition, so an event at or below its partition's
///     watermark has already been applied and is a redelivery.
/// </para>
/// <para>
///     The source connection is part of the key because positions are local to a database: a projection fed by two
///     tenant databases would otherwise discard one database's events as redeliveries of the other's.
/// </para>
/// <para>
///     The partition is part of the key because brokers only order sequence numbers within a partition. If a topic
///     is repartitioned, a stream can move to a partition whose sequence numbers are lower than those already
///     applied from its previous partition; a watermark shared across partitions would then discard the new
///     partition's events.
/// </para>
/// <para>
///     The watermarks are stored as a flat array of <see cref="ProjectionWatermark"/> entries rather than as the
///     dictionary used for lookups, so that any serializer can store them, including JSON serializers such as
///     Newtonsoft.Json and System.Text.Json, which cannot round-trip a dictionary keyed by a struct.
/// </para>
/// </remarks>
[Alias("Continuum.Streaming.ProjectionWatermarks.V1"), GenerateSerializer]
public sealed class ProjectionWatermarks
{
    [NonSerialized]
    private readonly Dictionary<SourceTopicPartition, StreamedEventSequence> _sequences = [];

    /// <summary>
    /// The number of source topic partitions with a watermark.
    /// </summary>
    [JsonIgnore, IgnoreDataMember]
    public int Count => _sequences.Count;

    /// <summary>
    /// The watermarks in the form they are stored in. For serializers only.
    /// </summary>
    /// <remarks>
    /// Getting builds a new array; setting replaces every watermark. Use <see cref="TryGet"/>,
    /// <see cref="IsApplied"/> and <see cref="Advance"/> instead.
    /// </remarks>
    [Id(0), EditorBrowsable(EditorBrowsableState.Never)]
    public ProjectionWatermark[] Entries
    {
        get => [.. _sequences.Select(pair => new ProjectionWatermark(
            pair.Key.SourceConnectionName,
            pair.Key.Topic,
            pair.Key.Partition,
            pair.Value.SequenceNumber.ToString(CultureInfo.InvariantCulture),
            pair.Value.SubSequenceNumber))];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _sequences.Clear();
            foreach (var entry in value)
            {
                _sequences[new SourceTopicPartition(entry.SourceConnectionName, entry.Topic, entry.Partition)]
                    = new StreamedEventSequence(
                        BigInteger.Parse(entry.SequenceNumber, NumberStyles.Integer, CultureInfo.InvariantCulture),
                        entry.SubSequenceNumber);
            }
        }
    }

    /// <summary>
    /// Gets the watermark for a topic partition of a source connection.
    /// </summary>
    /// <returns>True if anything has been applied from the topic partition.</returns>
    public bool TryGet(string sourceConnectionName, string topic, string partition, out StreamedEventSequence sequence)
        => _sequences.TryGetValue(new SourceTopicPartition(sourceConnectionName, topic, partition), out sequence);

    /// <summary>
    /// Determines whether the event at <paramref name="cursor"/> has already been applied.
    /// </summary>
    public bool IsApplied(IStreamedEventCursor cursor)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        return TryGet(cursor.SourceConnectionName, cursor.Topic, cursor.Partition, out var last) && ToSequence(cursor) <= last;
    }

    /// <summary>
    /// Records the event at <paramref name="cursor"/> as applied, advancing its partition's watermark if the event
    /// is ahead of it.
    /// </summary>
    /// <returns>True if the watermark moved.</returns>
    public bool Advance(IStreamedEventCursor cursor)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        var key = new SourceTopicPartition(cursor.SourceConnectionName, cursor.Topic, cursor.Partition);
        var sequence = ToSequence(cursor);
        if (_sequences.TryGetValue(key, out var last) && sequence <= last)
        {
            return false;
        }

        _sequences[key] = sequence;
        return true;
    }

    private static StreamedEventSequence ToSequence(IStreamedEventCursor cursor)
        => new(cursor.SequenceNumber, cursor.SubSequenceNumber);

    /// <summary>
    /// The scope a watermark applies to.
    /// </summary>
    /// <param name="SourceConnectionName">The source connection.</param>
    /// <param name="Topic">The source topic.</param>
    /// <param name="Partition">The partition of <paramref name="Topic"/>.</param>
    internal readonly record struct SourceTopicPartition(string SourceConnectionName, string Topic, string Partition);
}

/// <summary>
/// The stored form of the watermark for one topic partition of a source connection.
/// </summary>
/// <param name="SourceConnectionName">The source connection.</param>
/// <param name="Topic">The source topic.</param>
/// <param name="Partition">The partition of <paramref name="Topic"/>.</param>
/// <param name="SequenceNumber">
/// The sequence number of the last event applied from the partition, as invariant decimal text so that it stays exact
/// in JSON stores that cannot hold integers beyond 64 bits.
/// </param>
/// <param name="SubSequenceNumber">The sub sequence number of the last event applied from the partition.</param>
[Alias("Continuum.Streaming.ProjectionWatermark.V1"), GenerateSerializer, Immutable]
public readonly record struct ProjectionWatermark(
    string SourceConnectionName,
    string Topic,
    string Partition,
    string SequenceNumber,
    ulong SubSequenceNumber);
