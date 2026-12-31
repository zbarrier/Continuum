using Continuum.Streaming.Orleans.KurrentDB.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.Monitors;
using Continuum.Streams;
using Continuum.TypeMapping;

using Orleans.Storage;

namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Configuration;

/// <summary>
///     Options for a KurrentDB catch-up subscription.
/// </summary>
public class KurrentDBCatchupSubscriptionOptions
{
    /// <summary>Whether the subscription runs.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    ///     When no checkpoint is found, whether the subscription starts from the most recent event or from the
    ///     beginning of its source.
    /// </summary>
    /// <remarks>
    ///     The starting position is committed right away, so a restart before the first regular checkpoint does not
    ///     choose a new one. A stream subscription whose stream does not exist yet commits a position before the
    ///     stream's first event. Defaults to <see langword="false" />, because self-hosted subscriptions are mostly used to
    ///     catch up on history in batches.
    /// </remarks>
    public bool StartFromNow { get; set; }

    /// <summary>
    ///     What to do with an event whose type the type mapper cannot resolve. Defaults to
    ///     <see cref="UnknownEventTypeBehavior.Halt" />, because skipping an event silently loses it.
    /// </summary>
    public UnknownEventTypeBehavior UnknownEventTypeBehavior { get; set; } = UnknownEventTypeBehavior.Halt;

    /// <summary>
    ///     Whether link events are resolved to the events they point at.
    /// </summary>
    /// <remarks>
    ///     A resolved link is delivered as the event it points at, at the link's own position. Resolving links is
    ///     required to receive the events of <c>$ce-</c> and other projected link streams.
    /// </remarks>
    public bool ResolveLinkTos { get; set; } = true;

    /// <summary>
    ///     The names of the KurrentDB connections to read from, or empty for every connection registered with the
    ///     application. The subscription runs once per connection, each with its own checkpoint.
    /// </summary>
    /// <remarks>
    ///     A connection is a KurrentDB client registered as a keyed service. Names pointing at the same database count as
    ///     one connection: the first is used and the others are ignored with a warning. Limit the connections when one is
    ///     not meant to be read, for example one that only stores checkpoints.
    /// </remarks>
    public List<string> ConnectionNames { get; set; } = [];

    /// <summary>
    ///     The key used to resolve the keyed <see cref="GrainStorageSerializer" /> and <see cref="TypeMapper" /> when they
    ///     are not set. Defaults to the name of the connection being read. Event type names do not depend on the connection,
    ///     so with several connections, set one key to share one set of registrations.
    /// </summary>
    public string? TypeMapperKey { get; set; }

    /// <summary>The buffering options between reading and processing.</summary>
    public KurrentDBChannelBufferOptions BufferOptions { get; set; } = new();

    /// <summary>The checkpoint commit cadence.</summary>
    public KurrentDBCheckpointMonitorOptions CheckpointMonitorOptions { get; set; } = new();

    /// <summary>The backoff between attempts to process a batch that failed with a transient error.</summary>
    public KurrentDBBatchRetryOptions RetryOptions { get; set; } = new();

    /// <summary>The credentials used to subscribe.</summary>
    public KurrentDBSubscriptionCredentialsOptions Credentials { get; set; } = new();

    /// <summary>
    ///     The name of the one checkpoint store shared by every connection. When empty, each connection uses the store keyed
    ///     by its own name, such as a KurrentDB checkpoint store in the database being read, or the default store when it
    ///     has none. Checkpoints of different connections never collide, because the connection name is part of their key.
    /// </summary>
    public string? CheckpointConnectionName { get; set; }

    /// <summary>The checkpoint store shared by every connection, resolved from <see cref="CheckpointConnectionName" /> when not set.</summary>
    public ICheckpointStore<ulong>? CheckpointStore { get; set; }

    /// <summary>The serializer for event payloads, resolved from <see cref="TypeMapperKey" /> when not set.</summary>
    public IGrainStorageSerializer? GrainStorageSerializer { get; set; }

    /// <summary>The kinds of mapped types events are resolved with.</summary>
    public TypeMapKinds TypeMapKinds { get; set; } = TypeMapKinds.DomainEvent;

    /// <summary>The type mapper, resolved from <see cref="TypeMapKinds" /> and <see cref="TypeMapperKey" /> when not set.</summary>
    public ITypeMapper? TypeMapper { get; set; }

    /// <summary>The stream name parser, resolved by the name of the connection being read when not set, falling back to <see cref="DefaultKurrentDBStreamNameParser" />.</summary>
    public IStreamNameParser? StreamNameParser { get; set; }
}

/// <summary>
///     Buffering options for a catch-up subscription.
/// </summary>
public class KurrentDBChannelBufferOptions
{
    /// <summary>The maximum number of events processed per loop.</summary>
    public int MaxEventsPerProcessLoop { get; set; } = 100;

    /// <summary>The number of buffered events at which reading pauses.</summary>
    public int MaxUnprocessedEventsBeforeStop { get; set; } = 1_000;

    /// <summary>
    ///     What to do with a transaction the subscription has confirmed it only partially received, because the rest of
    ///     it was filtered out. Partiality is confirmed when an event of another transaction arrives, or when a
    ///     verification read after a quiet period finds no further event of it; a failed verification confirms nothing.
    ///     Defaults to <see cref="PartialTransactionHandling.Halt" />.
    /// </summary>
    public PartialTransactionHandling PartialTransactionHandling { get; set; } = PartialTransactionHandling.Halt;
}

/// <summary>
///     Retry options for a batch that failed with a transient error.
/// </summary>
/// <remarks>
///     Transient failures are retried indefinitely with exponential backoff and jitter, so an outage of a dependency does
///     not require restarting the worker. Non-transient failures stop the subscription.
/// </remarks>
public class KurrentDBBatchRetryOptions
{
    /// <summary>The delay the exponential backoff starts from.</summary>
    public TimeSpan BaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>The longest delay between two attempts.</summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(30);
}
