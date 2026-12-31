using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Orleans.Configuration;
using Orleans.Streams;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Catchup;

/// <summary>
///     Creates receivers backed by a client checkpointed KurrentDB catch-up subscription to <c>$all</c> or to a single
///     stream.
/// </summary>
/// <remarks>
///     The configured queue is read on every connection of the stream provider, each by its own receiver with its own
///     checkpoint. A receiver uses the shared keyed <see cref="KurrentDBClient" /> of its connection.
/// </remarks>
public sealed class KurrentDBCatchupSubscriptionReceiverFactory : IKurrentDBReceiverFactory
{
    private readonly IServiceProvider _serviceProvider;
    private readonly KurrentDBCatchupSubscriptionReceiverOptions _receiverOptions;
    private readonly string _name;
    private readonly KurrentDBCheckpointMarkerData _checkpointMarker;

    /// <summary>
    ///     Creates a new <see cref="KurrentDBCatchupSubscriptionReceiverFactory" />.
    /// </summary>
    /// <param name="serviceProvider">The service provider used to resolve the keyed client.</param>
    /// <param name="name">The stream provider name.</param>
    /// <param name="receiverOptions">
    ///     The receiver options. Their type selects the source: <see cref="KurrentDBAllStreamCatchupSubscriptionReceiverOptions" />
    ///     subscribes to <c>$all</c>, and <see cref="KurrentDBStreamCatchupSubscriptionReceiverOptions" /> to the stream named
    ///     by the queue.
    /// </param>
    public KurrentDBCatchupSubscriptionReceiverFactory(IServiceProvider serviceProvider, string name, KurrentDBCatchupSubscriptionReceiverOptions receiverOptions)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider, nameof(serviceProvider));
        ArgumentException.ThrowIfNullOrWhiteSpace(name, nameof(name));
        _serviceProvider = serviceProvider;
        ArgumentNullException.ThrowIfNull(receiverOptions, nameof(receiverOptions));
        _receiverOptions = receiverOptions;
        _name = name;
        _checkpointMarker = KurrentDBCheckpointMarkerData.Create(serviceProvider.GetOptionsByName<KurrentDBDataAdapterOptions>(name));
    }

    /// <inheritdoc />
    public KurrentDBReceiverOptionsBase ReceiverOptions => _receiverOptions;

    /// <inheritdoc />
    /// <remarks>
    ///     There is one queue per connection, named <c>{ConnectionName}/{StreamName}</c>.
    /// </remarks>
    public IReadOnlyList<KurrentDBQueue> Queues
    {
        get
        {
            var streamName = _serviceProvider.GetOptionsByName<KurrentDBOptions>(_name).Queues.Single();
            return _serviceProvider.GetRequiredKeyedService<KurrentDBStreamConnections>(_name).Names
                .Select(connectionName => new KurrentDBQueue($"{connectionName}/{streamName}", connectionName, streamName))
                .ToList();
        }
    }

    /// <inheritdoc />
    public IKurrentDBQueueCache CreateQueueCache(KurrentDBQueueCacheContext context)
    {
        ArgumentNullException.ThrowIfNull(context, nameof(context));
        var logger = context.CreateLogger<KurrentDBCatchupQueueCache>();
        // The client owns the checkpoint, so only events every cursor has finished with may be purged and checkpointed.
        var cursorTracker = new KurrentDBCursorTracker();
        var evictionStrategy = new KurrentDBCatchupEvictionStrategy(logger, context.TimePurge, context.CacheMonitor, context.StatisticMonitorWriteInterval, context.DataAdapter, cursorTracker);
        return new KurrentDBCatchupQueueCache(context.Queue, KurrentDBCatchupQueueAdapterReceiver.MaxMessagesPerRead, context.BufferPool, context.DataAdapter, evictionStrategy, cursorTracker, logger, context.CacheMonitor, context.StatisticMonitorWriteInterval, context.MetadataMinTimeInCache)
        {
            PartialTransactionHandling = _receiverOptions.PartialTransactionHandling,
        };
    }

    /// <inheritdoc />
    public StreamProviderDirection Direction => StreamProviderDirection.ReadOnly;

    /// <inheritdoc />
    public IKurrentDBReceiver Create(KurrentDBReceiverSettings settings, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(settings, nameof(settings));
        // The client is a keyed singleton shared by everything using this connection. It is owned by the container, so
        // receivers must not dispose it.
        var client = _serviceProvider.GetRequiredKeyedService<KurrentDBClient>(settings.ConnectionName);
        var checkpointStore = KurrentDBCatchupCheckpointStore.Resolve(_serviceProvider, _receiverOptions, settings.ConnectionName, _name);
        return new KurrentDBCatchupSubscriptionReceiver(client, settings, checkpointStore, logger, _checkpointMarker);
    }

    /// <inheritdoc />
    public IKurrentDBQueueAdapterReceiver CreateQueueAdapterReceiver(KurrentDBQueueAdapterReceiverContext context) => new KurrentDBCatchupQueueAdapterReceiver(context);

    /// <inheritdoc />
    public IKurrentDBProducer CreateProducer(string queueName, ILoggerFactory loggerFactory) =>
        throw new NotSupportedException("Catch-up subscriptions are read only. Their events are produced by event sourced grains, not by the stream provider.");
}
