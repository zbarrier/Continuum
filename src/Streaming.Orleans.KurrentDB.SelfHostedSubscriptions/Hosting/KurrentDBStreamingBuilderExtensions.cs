using System.Diagnostics.Metrics;

using Continuum.Streaming.Orleans.KurrentDB;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Diagnostics;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Hosting;
using Continuum.TypeMapping;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Orleans.Configuration;

namespace Continuum.Orleans.Hosting;

/// <summary>
///     Registers KurrentDB catch-up subscriptions and checkpoint stores.
/// </summary>
public static class KurrentDBStreamingBuilderExtensions
{
    const string CatchupSubscriptionsConfigKeyPrefix = "Continuum:KurrentDB:Subscriptions";

    /// <summary>
    ///     Registers a catch-up subscription to <c>$all</c> as a hosted service, binding its options from configuration.
    /// </summary>
    /// <remarks>
    ///     The subscription runs once on each KurrentDB connection registered with the application, or on those in
    ///     <see cref="KurrentDBCatchupSubscriptionOptions.ConnectionNames" />. Each connection has its own instance,
    ///     created in its own scope, so register the handlers the subscription uses as scoped.
    /// </remarks>
    /// <param name="builder">The host builder.</param>
    /// <param name="subscriptionInfo">The subscription to register.</param>
    /// <param name="typeMapKinds">The kinds of mapped types the subscription resolves events with.</param>
    /// <returns>The host builder.</returns>
    public static IHostApplicationBuilder AddKurrentDBAllStreamCatchupSubscription(this IHostApplicationBuilder builder,
        KurrentDBAllStreamCatchupSubscriptionInfo subscriptionInfo,
        TypeMapKinds typeMapKinds = TypeMapKinds.DomainEvent)
    {
        return builder.AddKurrentDBCatchupSubscription(subscriptionInfo, typeMapKinds);
    }

    /// <summary>
    ///     Registers a catch-up subscription to a single stream as a hosted service, binding its options from configuration.
    /// </summary>
    /// <remarks>
    ///     The subscription runs once on each KurrentDB connection registered with the application, or on those in
    ///     <see cref="KurrentDBCatchupSubscriptionOptions.ConnectionNames" />. Each connection has its own instance,
    ///     created in its own scope, so register the handlers the subscription uses as scoped.
    /// </remarks>
    /// <param name="builder">The host builder.</param>
    /// <param name="subscriptionInfo">The subscription to register.</param>
    /// <param name="typeMapKinds">The kinds of mapped types the subscription resolves events with.</param>
    /// <returns>The host builder.</returns>
    public static IHostApplicationBuilder AddKurrentDBStreamCatchupSubscription(this IHostApplicationBuilder builder,
        KurrentDBStreamCatchupSubscriptionInfo subscriptionInfo,
        TypeMapKinds typeMapKinds = TypeMapKinds.DomainEvent)
    {
        return builder.AddKurrentDBCatchupSubscription(subscriptionInfo, typeMapKinds);
    }

    private static IHostApplicationBuilder AddKurrentDBCatchupSubscription(this IHostApplicationBuilder builder,
        KurrentDBCatchupSubscriptionInfo subscriptionInfo,
        TypeMapKinds typeMapKinds)
    {
        builder.Services.AddOptions<KurrentDBCatchupSubscriptionOptions>(subscriptionInfo.Name)
            .BindConfiguration($"{CatchupSubscriptionsConfigKeyPrefix}:{subscriptionInfo.Name}")
            .Configure<IServiceProvider>((options, serviceProvider) =>
            {
                options.TypeMapKinds = typeMapKinds;
            });

        builder.Services.AddTransient<IConfigurationValidator>(sp => new KurrentDBCatchupSubscriptionOptionsValidator(sp.GetRequiredService<IOptionsMonitor<KurrentDBCatchupSubscriptionOptions>>().Get(subscriptionInfo.Name), subscriptionInfo));
        builder.Services.ConfigureNamedOptionForLogging<KurrentDBCatchupSubscriptionOptions>(subscriptionInfo.Name);

        builder.Services.TryAddSingleton<KurrentDBCatchupSubscriptionStatusRegistry>();
        builder.Services.TryAddSingleton(sp => new KurrentDBCatchupSubscriptionMetrics(
            sp.GetRequiredService<KurrentDBCatchupSubscriptionStatusRegistry>(), sp.GetService<IMeterFactory>()));
        builder.Services.TryAddSingleton(sp => new KurrentDBConnections(builder.Services, sp, sp.GetRequiredService<ILogger<KurrentDBConnections>>()));
        builder.Services.TryAddScoped(_ => new KurrentDBSubscriptionContext());
        builder.Services.AddScoped(subscriptionInfo.Type);
        builder.Services.AddSingleton<IHostedService>(sp => new KurrentDBCatchupSubscriptionManager(subscriptionInfo, sp,
            sp.GetRequiredService<KurrentDBConnections>(), sp.GetRequiredService<ILogger<KurrentDBCatchupSubscriptionManager>>()));

        return builder;
    }
}
