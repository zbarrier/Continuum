using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Diagnostics;

using Orleans.Configuration;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider;

/// <summary>
///     KurrentDB subscription settings for stream receiver.
/// </summary>
public class KurrentDBReceiverSettings
{
    /// <summary>
    ///     KurrentDB options.
    /// </summary>
    public KurrentDBOptions Options { get; set; } = null!;

    /// <summary>
    ///     KurrentDB receiver options for the subscription strategy selected on this stream provider.
    ///     Receivers downcast this to the concrete options type they require.
    /// </summary>
    public KurrentDBReceiverOptionsBase ReceiverOptions { get; set; } = null!;

    /// <summary>
    ///     Consumer group name, made of the Orleans service id and the stream provider name.
    /// </summary>
    /// <remarks>
    ///     Persistent subscriptions use it as the KurrentDB consumer group. <c>$all</c> subscriptions use it, with the
    ///     connection name, as the checkpoint key.
    /// </remarks>
    public string ConsumerGroup { get; set; } = null!;

    /// <summary>
    ///     The name of the queue, unique within the stream provider. For persistent subscriptions it is also the KurrentDB
    ///     stream.
    /// </summary>
    public string QueueName { get; set; } = null!;

    /// <summary>
    ///     The name of the KurrentDB connection the queue is read on.
    /// </summary>
    public string ConnectionName { get; set; } = null!;

    /// <summary>
    ///     The KurrentDB stream backing the queue.
    /// </summary>
    public string StreamName { get; set; } = null!;

    /// <summary>
    ///     The parser for the names of streams read by the receiver, or <see langword="null" /> for the default.
    /// </summary>
    public Continuum.Streams.IStreamNameParser? StreamNameParser { get; set; }

    /// <summary>
    ///     Reports the receiver status and metrics, or <see langword="null" /> when diagnostics are not registered.
    /// </summary>
    public KurrentDBQueueReceiverDiagnostics? Diagnostics { get; set; }
}
