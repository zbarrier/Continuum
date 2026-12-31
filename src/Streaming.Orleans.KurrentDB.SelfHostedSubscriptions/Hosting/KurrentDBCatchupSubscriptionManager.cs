using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Configuration;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Hosting;

/// <summary>
///     Runs one registered catch-up subscription on each of its KurrentDB connections. Every connection has its own
///     instance of the subscription, created in its own dependency injection scope, so one that stops leaves the others
///     running.
/// </summary>
internal sealed class KurrentDBCatchupSubscriptionManager(KurrentDBCatchupSubscriptionInfo subscriptionInfo,
    IServiceProvider serviceProvider,
    KurrentDBConnections connections,
    ILogger<KurrentDBCatchupSubscriptionManager> logger) : BackgroundService, IAsyncDisposable
{
    private readonly List<AsyncServiceScope> _scopes = [];
    private readonly List<BackgroundService> _subscriptions = [];

    /// <inheritdoc />
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        var options = subscriptionInfo.GetOptions?.Invoke(serviceProvider)
            ?? serviceProvider.GetRequiredService<IOptionsMonitor<KurrentDBCatchupSubscriptionOptions>>().Get(subscriptionInfo.Name);
        if (!options.Enabled)
        {
            logger.SubscriptionDisabled(subscriptionInfo.Name);
            return;
        }

        var connectionNames = connections.Select(options.ConnectionNames);
        logger.StartingSubscription(subscriptionInfo.Name, string.Join(", ", connectionNames));

        // All of them are created before any is started, so a missing registration fails the host before events are handled.
        foreach (var connectionName in connectionNames)
        {
            var scope = serviceProvider.CreateAsyncScope();
            _scopes.Add(scope);
            scope.ServiceProvider.GetRequiredService<KurrentDBSubscriptionContext>().ConnectionName = connectionName;
            _subscriptions.Add((BackgroundService)scope.ServiceProvider.GetRequiredService(subscriptionInfo.Type));
        }
        foreach (var subscription in _subscriptions)
        {
            await subscription.StartAsync(cancellationToken);
        }
        await base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The host only watches the services registered with it, so an exception of a subscription, such as an invalid
        // stream name, is passed on from here. One stopped by a failed batch ends normally and does not affect the others.
        await foreach (var completed in Task.WhenEach(_subscriptions.Select(subscription => subscription.ExecuteTask ?? Task.CompletedTask)))
        {
            await completed;
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await Task.WhenAll(_subscriptions.Select(subscription => subscription.StopAsync(cancellationToken)));
        await base.StopAsync(cancellationToken);
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        foreach (var scope in _scopes)
        {
            scope.Dispose();
        }
        _scopes.Clear();
        base.Dispose();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var scope in _scopes)
        {
            await scope.DisposeAsync();
        }
        _scopes.Clear();
        base.Dispose();
    }
}

internal static partial class KurrentDBCatchupSubscriptionManagerLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Subscription '{SubscriptionName}' is disabled.")]
    public static partial void SubscriptionDisabled(this ILogger logger, string subscriptionName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting subscription '{SubscriptionName}' on KurrentDB connections: {ConnectionNames}.")]
    public static partial void StartingSubscription(this ILogger logger, string subscriptionName, string connectionNames);
}
