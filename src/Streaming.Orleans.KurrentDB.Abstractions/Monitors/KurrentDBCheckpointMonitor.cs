using System.ComponentModel.DataAnnotations;

using Microsoft.Extensions.Logging;

using Continuum.Streaming.Orleans;
using Continuum.Streaming.Orleans.KurrentDB.Extensions;

namespace Continuum.Streaming.Orleans.KurrentDB.Monitors;

/// <summary>
///     Controls how often a subscription commits its checkpoint.
/// </summary>
public sealed class KurrentDBCheckpointMonitorOptions
{
    /// <summary>
    ///     The interval, in filtered events, at which KurrentDB reports a checkpoint to a filtered subscription.
    /// </summary>
    [Required, Range(1, 1_000_000)]
    public uint KurrentDBCheckpointInterval { get; set; } = 480; // 32 X KurrentDBCheckpointInterval (32 x 469 = 15_008)

    /// <summary>
    ///     The number of processed events after which the checkpoint is committed.
    /// </summary>
    [Required, Range(1, 1_000_000)]
    public ulong MaxEventsBeforeCommit { get; set; } = 10000;

    /// <summary>
    ///     The time after which a pending checkpoint is committed.
    /// </summary>
    /// <remarks>
    ///     This is checked when events or checkpoint messages arrive, not on a background timer, so an idle
    ///     subscription keeps its last position uncommitted until more arrive or it shuts down, which flushes it. A
    ///     crash while idle only replays that uncommitted tail, which delivery already tolerates as at-least-once.
    /// </remarks>
    [Required, TimeSpanRange("00:00:01", "1.00:00:00")]
    public TimeSpan MaxTimeBeforeCommit { get; set; } = TimeSpan.FromSeconds(20);
}

/// <summary>
///     Tracks a subscription's position and commits it to an <see cref="ICheckpointStore{T}" /> when due.
/// </summary>
public sealed class KurrentDBCheckpointMonitor
{
    /// <summary>
    ///     A checkpoint meaning the subscription starts before the first event of its stream.
    /// </summary>
    /// <remarks>
    ///     A single stream subscription that starts from now on a stream that does not exist yet commits this, so a
    ///     restart before the first regular commit still reads the stream from its beginning. Stream revisions never
    ///     reach this value.
    /// </remarks>
    public const ulong StreamStartPosition = ulong.MaxValue;

    private readonly ILogger _logger;
    private readonly KurrentDBCheckpointMonitorOptions _options;
    private readonly ICheckpointStore<ulong> _checkpointStore;
    private readonly string _streamName;
    private readonly TimeProvider _timeProvider;
    private long _lastCommitTimestamp;

    private bool _currentPositionNotCommitted;
    private ulong? _currentPosition;
    private ulong _eventsProcessedSinceLastCommit;

    /// <summary>
    ///     Initializes a new instance of the <see cref="KurrentDBCheckpointMonitor" /> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="options">The commit cadence options.</param>
    /// <param name="checkpointStore">The store checkpoints are committed to.</param>
    /// <param name="sourceConnectionName">The connection the subscription reads from.</param>
    /// <param name="subscriptionName">The subscription whose checkpoint is tracked.</param>
    /// <param name="streamName">The stream the subscription reads.</param>
    /// <param name="timeProvider">The time provider used to measure time since the last commit, or <see langword="null" /> for the system clock.</param>
    public KurrentDBCheckpointMonitor(ILogger? logger,
        KurrentDBCheckpointMonitorOptions? options,
        ICheckpointStore<ulong>? checkpointStore,
        string? sourceConnectionName,
        string? subscriptionName,
        string? streamName,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(logger, nameof(logger));
        ArgumentNullException.ThrowIfNull(options, nameof(options));
        ArgumentNullException.ThrowIfNull(checkpointStore, nameof(checkpointStore));
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceConnectionName, nameof(sourceConnectionName));
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionName, nameof(subscriptionName));
        ArgumentException.ThrowIfNullOrWhiteSpace(streamName, nameof(streamName));

        _logger = logger;
        _options = options;
        _checkpointStore = checkpointStore;
        Key = new CheckpointKey(sourceConnectionName, subscriptionName, KurrentDBStreamedEventConversions.DefaultPartitionId);
        _streamName = streamName;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _lastCommitTimestamp = _timeProvider.GetTimestamp();

        _currentPositionNotCommitted = false;
        _currentPosition = null;
        _eventsProcessedSinceLastCommit = 0;
    }

    /// <summary>
    /// The checkpoint this monitor tracks.
    /// </summary>
    public CheckpointKey Key { get; }

    /// <summary>
    ///     Gets the last known checkpoint position.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The position, or <see langword="null" /> when no checkpoint has been stored.</returns>
    public async Task<ulong?> GetLastCheckpointAsync(CancellationToken cancellationToken = default)
    {
        if (_currentPosition.HasValue)
        {
            return _currentPosition;
        }

        _currentPosition = await _checkpointStore.GetLastCheckpointAsync(Key, cancellationToken);
        return _currentPosition;
    }

    /// <summary>
    ///     Records an event as processed and commits the checkpoint if it is due.
    /// </summary>
    /// <param name="streamedEvent">The processed event.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true" /> if the checkpoint was committed.</returns>
    public ValueTask<bool> TryCheckpointAsync(IStreamedEvent<object> streamedEvent, CancellationToken cancellationToken = default)
    {
        // Both subscription kinds put their resume position in the cursor: the $all commit position, or the event
        // number within the subscribed stream.
        ulong position = streamedEvent.Cursor.ToKurrentDBPosition(streamedEvent.StreamName.Value);

        return TryCheckpointAsync(position, cancellationToken);
    }

    /// <summary>
    ///     Records a position as processed and commits the checkpoint if it is due.
    /// </summary>
    /// <param name="position">The processed position.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true" /> if the checkpoint was committed.</returns>
    public ValueTask<bool> TryCheckpointAsync(ulong position, CancellationToken cancellationToken = default) =>
        TryCheckpointAsync(position, 1, cancellationToken);

    /// <summary>
    ///     Records a position as processed after handling a number of events, and commits the checkpoint if it is due.
    /// </summary>
    /// <param name="position">The processed position.</param>
    /// <param name="eventCount">The number of events processed up to and including <paramref name="position" />.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true" /> if the checkpoint was committed.</returns>
    public ValueTask<bool> TryCheckpointAsync(ulong position, int eventCount, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(eventCount);

        var hasBeenProcessed = _currentPosition is { } currentPosition && currentPosition != StreamStartPosition && position <= currentPosition;
        if (hasBeenProcessed)
        {
            return ValueTask.FromResult(false);
        }

        _currentPosition = position;
        _currentPositionNotCommitted = true;
        _eventsProcessedSinceLastCommit += (ulong)eventCount;

        return TryCheckpointAsync(cancellationToken);
    }

    private async ValueTask<bool> TryCheckpointAsync(CancellationToken cancellationToken)
    {
        var commitNotDue = _eventsProcessedSinceLastCommit < _options.MaxEventsBeforeCommit && _timeProvider.GetElapsedTime(_lastCommitTimestamp) < _options.MaxTimeBeforeCommit;
        if (commitNotDue)
        {
            return false;
        }

        await CommitCheckpointAsync(cancellationToken);
        Reset();

        return true;
    }

    /// <summary>
    ///     Commits a starting position immediately, bypassing the commit cadence.
    /// </summary>
    /// <remarks>
    ///     Used when a subscription has no checkpoint and starts from a known position, so a reconnect or restart before
    ///     the first regular commit resumes from that position instead of choosing a new one.
    /// </remarks>
    /// <param name="position">The position to commit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task CommitInitialCheckpointAsync(ulong position, CancellationToken cancellationToken = default)
    {
        _currentPosition = position;
        await CommitCheckpointAsync(cancellationToken);
        Reset();
    }

    /// <summary>
    ///     Commits any uncommitted position and stops tracking.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task CloseAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (_currentPositionNotCommitted)
            {
                await CommitCheckpointAsync(cancellationToken);
            }
        }
        finally
        {
            _currentPositionNotCommitted = false;
            _currentPosition = null;
            _eventsProcessedSinceLastCommit = 0;
        }
    }

    private Task CommitCheckpointAsync(CancellationToken cancellationToken)
    {
        _logger.CommittingCheckpoint(Key.SubscriptionName, Key.SourceConnectionName, _streamName, _currentPosition);
        return _checkpointStore.StoreCheckpointAsync(Key, _currentPosition!.Value, cancellationToken);
    }

    private void Reset()
    {
        _currentPositionNotCommitted = false;
        _eventsProcessedSinceLastCommit = 0;
        _lastCommitTimestamp = _timeProvider.GetTimestamp();
    }
}

internal static partial class KurrentDBCheckpointMonitorLog
{
	[LoggerMessage(Level = LogLevel.Debug, Message = "Subscription '{SubscriptionName}' on connection '{ConnectionName}' for stream '{StreamName}' committing checkpoint at position '{CommitPosition}'.")]
	public static partial void CommittingCheckpoint(this ILogger logger, string subscriptionName, string connectionName, string streamName, ulong? commitPosition);
}
