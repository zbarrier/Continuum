using System.Text;

using Continuum.Events;
using Continuum.Orleans.Events;
using Continuum.Orleans.Streams;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Catchup;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests.Grains;
using Continuum.TypeMapping;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Orleans.Configuration;
using Orleans.Providers.Streams.Common;
using Orleans.Runtime;
using Orleans.Serialization;
using Orleans.Storage;
using Orleans.Streams;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests;

/// <summary>
///     Verifies that a checkpoint marker cached at the same position as an event never hides that event from a cursor.
///     KurrentDB sends such a checkpoint at the end of catch-up, right behind the last matching event.
/// </summary>
public class KurrentDBCatchupQueueCacheCheckpointMarkerTests
{
    private static readonly Serializer OrleansSerializer = new ServiceCollection().AddSerializer().BuildServiceProvider().GetRequiredService<Serializer>();

    private static readonly DateTime Start = DateTime.UtcNow.AddHours(-1);

    private readonly KurrentDBDataAdapterOptions _options;
    private readonly KurrentDBCatchupQueueCache _cache;
    private readonly List<ulong> _checkpoints = [];

    // Each event's payload is its name, so a delivered batch shows which events reached a stream.
    private sealed class NameSerializer : IGrainStorageSerializer
    {
        public BinaryData Serialize<T>(T? input) => BinaryData.FromBytes([1]);

        public T Deserialize<T>(BinaryData input) => (T)(object)new ChatMessage(input.ToString(), string.Empty, default);
    }

    public KurrentDBCatchupQueueCacheCheckpointMarkerTests()
    {
        var typeMapper = new DefaultTypeMapAttributeMapper();
        typeMapper.RegisterKnownTypes(TypeMapKinds.DomainEvent);
        _options = new KurrentDBDataAdapterOptions
        {
            ProviderName = "test",
            TypeMapper = typeMapper,
            GrainStorageSerializer = new NameSerializer(),
        };
        var adapter = new KurrentDBQueueDataAdapter(OrleansSerializer, _options);
        var logger = NullLogger.Instance;
        var bufferPool = new ObjectPool<FixedSizeBuffer>(() => new FixedSizeBuffer(1 << 16));
        var cursorTracker = new KurrentDBCursorTracker();
        // Zero limits purge every record that is older than the newest one, once nothing is still reading it.
        var timePurge = new TimePurgePredicate(TimeSpan.Zero, TimeSpan.Zero);
        var evictionStrategy = new KurrentDBCatchupEvictionStrategy(logger, timePurge, null, null, adapter, cursorTracker);
        _cache = new KurrentDBCatchupQueueCache("queue", 100, bufferPool, adapter, evictionStrategy, cursorTracker, logger, null!, null, null)
        {
            OnCheckpointablePosition = _checkpoints.Add,
        };
    }

    private static StreamedEvent<KurrentDBRawEvent> Event(string name, string category, ulong position, TransactionInfo? transaction = null, string[]? targets = null, DateTime? timestamp = null)
    {
        var stream = new StreamName($"{category}-1", category, null, "1");
        return new(Guid.NewGuid(), "Tests.ChatMessage", stream, 0, new StreamedEventCursor("test", stream.Category, stream.Value, position, 0), timestamp ?? Start,
            new KurrentDBRawEvent(Encoding.UTF8.GetBytes(name)),
            EventMetadata.Create(null, null, null, transaction ?? new TransactionInfo(Guid.NewGuid(), 1, 1, 0), null, targets, null));
    }

    private StreamedEvent<KurrentDBRawEvent> Marker(ulong position) =>
        KurrentDBCatchupStreamedEventFactory.CheckpointMarker(position, "test", KurrentDBCheckpointMarkerData.Create(_options));

    private static string[] Names(IBatchContainer container) =>
        [.. container.GetEvents<IStreamedEvent<object>>().Select(e => ((ChatMessage)e.Item1.Event).Author)];

    private string[] ReadFrom(StreamPosition position)
    {
        var cursor = _cache.GetCursor(position.StreamId, position.SequenceToken);
        try
        {
            var names = new List<string>();
            while (_cache.TryGetNextMessage(cursor, out var container))
            {
                names.AddRange(Names(container));
            }
            return [.. names];
        }
        finally
        {
            _cache.ReleaseCursor(cursor);
        }
    }

    [Fact]
    public void An_Event_Is_Read_When_A_Marker_At_Its_Position_Is_Cached_With_It()
    {
        var positions = _cache.Add([Event("e0", "order", 100), Marker(100)], Start);

        Assert.Equal(["e0"], ReadFrom(positions[0]));
    }

    [Fact]
    public void An_Event_Is_Read_When_A_Marker_At_Its_Position_Is_Cached_Later()
    {
        var positions = _cache.Add([Event("e0", "order", 100)], Start);
        _cache.Add([Marker(100)], Start);

        Assert.Equal(["e0"], ReadFrom(positions[0]));
    }

    [Fact]
    public void A_Caught_Up_Cursor_Reads_Its_Next_Event_When_A_Marker_At_Its_Position_Is_Cached_With_It()
    {
        var positions = _cache.Add([Event("e0", "order", 100)], Start);
        var cursor = _cache.GetCursor(positions[0].StreamId, positions[0].SequenceToken);
        while (_cache.TryGetNextMessage(cursor, out _))
        {
        }
        _cache.RecordCaughtUp(cursor);

        _cache.Add([Event("e1", "order", 200), Marker(200)], Start);

        Assert.True(_cache.TryGetNextMessage(cursor, out var container));
        Assert.Equal(["e1"], Names(container));
    }

    [Fact]
    public void Every_Stream_Of_A_Transaction_Is_Read_When_A_Marker_Follows_At_Its_Position()
    {
        var id = Guid.NewGuid();
        var positions = _cache.Add(
        [
            Event("e0", "order", 100, new TransactionInfo(id, 3, 2, 0), targets: ["client/1"]),
            Event("e1", "stock", 200, new TransactionInfo(id, 3, 1, 0)),
            Event("e2", "order", 300, new TransactionInfo(id, 3, 2, 1)),
            Marker(300),
        ], Start);

        // The two participants, the target, and the marker.
        Assert.Equal(4, positions.Count);
        Assert.Equal(["e0", "e2"], ReadFrom(positions[0]));
        Assert.Equal(["e1"], ReadFrom(positions[1]));
        Assert.Equal(["e0", "e1", "e2"], ReadFrom(positions[2]));
    }

    [Fact]
    public void The_Checkpoint_Waits_For_The_Event_And_Then_Moves_To_The_Marker()
    {
        // The event at 300 belongs to another stream. It is there because only records older than the newest are purged.
        var positions = _cache.Add([Event("e0", "order", 100), Marker(100), Marker(200), Event("e1", "stock", 300, timestamp: DateTime.UtcNow.AddMinutes(1))], Start);
        var cursor = _cache.GetCursor(positions[0].StreamId, positions[0].SequenceToken);
        _cache.SignalPurge();
        Assert.Empty(_checkpoints);

        Assert.True(_cache.TryGetNextMessage(cursor, out var container));
        Assert.Equal(["e0"], Names(container));
        _cache.SignalPurge();
        Assert.Empty(_checkpoints);

        _cache.RecordDelivered(cursor, 100);
        _cache.SignalPurge();
        Assert.Equal([100UL], _checkpoints);

        Assert.False(_cache.TryGetNextMessage(cursor, out _));
        _cache.RecordCaughtUp(cursor);
        _cache.SignalPurge();
        Assert.Equal([100UL, 200UL], _checkpoints);
    }
}
