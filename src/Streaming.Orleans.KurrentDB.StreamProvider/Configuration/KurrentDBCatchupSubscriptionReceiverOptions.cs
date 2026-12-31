using Continuum;
using Continuum.Streaming;
using Continuum.Streaming.Orleans.KurrentDB.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.Monitors;

namespace Orleans.Configuration;

/// <summary>
///     Receiver options shared by the KurrentDB catch-up subscription strategies.
/// </summary>
/// <remarks>
///     <para>
///         With these strategies the client owns the read position of each connection, which is persisted through an
///         <see cref="ICheckpointStore{T}" /> and throttled by <see cref="CheckpointMonitorOptions" />.
///     </para>
///     <para>
///         A catch-up subscription reads one source, either <c>$all</c> or a single stream, so
///         <see cref="KurrentDBOptions.Queues" /> is validated to contain exactly one entry, which names that source.
///         The checkpoint is stored under the connection and subscription names, and a subscription name is permanently bound to its
///         source and checkpoint. To replay, or to change the source, use a new consumer group (for example
///         <c>Projections-V2</c>), which starts with no checkpoint.
///     </para>
/// </remarks>
public abstract class KurrentDBCatchupSubscriptionReceiverOptions : KurrentDBReceiverOptionsBase
{
    /// <summary>
    ///     Indicates whether link events should be resolved to the events they point at.
    /// </summary>
    /// <remarks>
    ///     A resolved link is delivered as the event it points at, at the link's own position. Resolving links is
    ///     required to receive the events of <c>$ce-</c> and other projected link streams.
    /// </remarks>
    public bool ResolveLinkTos { get; set; } = true;

    /// <summary>
    ///     The number of Orleans reads, of up to 1000 events each, that can be read and held in memory
    ///     ahead of the cache.
    /// </summary>
    /// <remarks>
    ///     When the buffer is full the subscription waits for Orleans to drain it, so a catch-up from the start does
    ///     not read the whole source into memory. A larger buffer smooths bursts at the cost of memory.
    /// </remarks>
    public int BufferCapacityMultiplier { get; set; } = 10;

    /// <summary>
    ///     What to do with a transaction the subscription only received part of, which happens when the subscription
    ///     filter excludes some of its events.
    /// </summary>
    /// <remarks>
    ///     A transaction is only treated as partial once KurrentDB confirms it. When no further event arrives, a short
    ///     verification read is made after a few seconds; a failed read never confirms anything, so a dropped
    ///     connection only delays the decision. See <see cref="PartialTransactionHandling" />.
    /// </remarks>
    public PartialTransactionHandling PartialTransactionHandling { get; set; } = PartialTransactionHandling.Halt;

    /// <summary>
    ///     The key of the <see cref="ICheckpointStore{T}" /> that stores the checkpoints of every connection. When not
    ///     set, each connection uses the store keyed by its own name, or the unkeyed one when it has none.
    /// </summary>
    [Redact]
    public string? CheckpointConnectionName { get; set; }

    /// <summary>
    ///     Controls how frequently the read position is committed to the checkpoint store.
    /// </summary>
    public KurrentDBCheckpointMonitorOptions CheckpointMonitorOptions { get; set; } = new();

    /// <summary>
    ///     The store used to persist the read position of every connection. When not set, it is resolved as described on
    ///     <see cref="CheckpointConnectionName" />.
    /// </summary>
    [Redact]
    public ICheckpointStore<ulong>? CheckpointStore { get; set; }
}
