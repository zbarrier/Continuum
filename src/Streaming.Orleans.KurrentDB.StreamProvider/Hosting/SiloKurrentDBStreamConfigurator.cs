using Continuum.Orleans.KurrentDB;
using Continuum.Streaming.Orleans.KurrentDB;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Orleans.Configuration;

namespace Orleans.Hosting;

/// <summary>
///     Configures a persistent stream provider based on KurrentDB for use with Orleans silos.
/// </summary>
public class SiloKurrentDBStreamConfigurator : SiloRecoverableStreamConfigurator, ISiloKurrentDBStreamConfigurator
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SiloKurrentDBStreamConfigurator" /> class.
    /// </summary>
    /// <param name="name">The name of the stream provider being configured.</param>
    /// <param name="configureServicesDelegate">A delegate used to configure the services collection.</param>
    public SiloKurrentDBStreamConfigurator(string name, Action<Action<IServiceCollection>> configureServicesDelegate)
        : base(name, configureServicesDelegate, KurrentDBQueueAdapterFactory.Create)
    {
        ConfigureDelegate(services =>
            {
                services.AddKurrentDBExceptionSerialization();
                services.TryAddSingleton<KurrentDBQueueReceiverStatusRegistry>();
                services.TryAddSingleton<KurrentDBStreamProviderMetrics>();
                services.AddKurrentDBStreamCore(name)
                        .ConfigureNamedOptionForLogging<KurrentDBStreamCachePressureOptions>(name)
                        .ConfigureNamedOptionForLogging<KurrentDBStreamCacheBufferPoolOptions>(name)
                        .AddTransient<IConfigurationValidator>(sp => new KurrentDBStreamCacheBufferPoolOptionsValidator(sp.GetOptionsByName<KurrentDBStreamCacheBufferPoolOptions>(name), name));
            });
    }
}
