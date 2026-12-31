using Continuum.Streaming.Orleans.KurrentDB;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Persistent;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Orleans.Configuration;

namespace Orleans.Hosting;

/// <summary>
///     Service registrations shared by the silo and cluster client stream configurators.
/// </summary>
internal static class KurrentDBStreamServiceCollectionExtensions
{
    /// <summary>
    ///     Adds what the queue adapter of a stream provider needs on both a silo and a cluster client.
    /// </summary>
    public static IServiceCollection AddKurrentDBStreamCore(this IServiceCollection services, string name)
    {
        services.PostConfigure<KurrentDBOptions>(name, options =>
        {
            if (string.IsNullOrWhiteSpace(options.Name))
            {
                options.Name = name;
            }
        });
        // The data adapter options are always needed: the adapter has to be able to read events written by the event
        // sourcing storage, which use its serializer and type mapper rather than the Orleans ones.
        services.AddTransient<IPostConfigureOptions<KurrentDBDataAdapterOptions>, DefaultKurrentDBDataAdapterOptionsConfigurator>();
        // The service collection is read on first use, so clients registered after this provider are found too.
        services.TryAddSingleton(sp => new KurrentDBConnections(services, sp, sp.GetRequiredService<ILogger<KurrentDBConnections>>()));
        services.AddKeyedSingleton(name, (sp, _) => new KurrentDBStreamConnections(sp.GetRequiredService<KurrentDBConnections>(), sp.GetOptionsByName<KurrentDBOptions>(name), name));
        return services.ConfigureNamedOptionForLogging<KurrentDBOptions>(name)
                       .ConfigureNamedOptionForLogging<KurrentDBDataAdapterOptions>(name)
                       .AddTransient<IConfigurationValidator>(sp => new KurrentDBOptionsValidator(sp.GetOptionsByName<KurrentDBOptions>(name), name))
                       .AddTransient<IConfigurationValidator>(sp => new KurrentDBDataAdapterOptionsValidator(sp.GetOptionsByName<KurrentDBDataAdapterOptions>(name), name));
    }

    /// <summary>
    ///     Adds the persistent subscription strategy, which is also the one that writes events.
    /// </summary>
    public static IServiceCollection AddKurrentDBPersistentSubscriptionStrategy(this IServiceCollection services, string name)
    {
        return services.AddTransient<IConfigurationValidator>(sp => new KurrentDBPersistentConnectionValidator(sp, name))
                       .AddKeyedSingleton<IKurrentDBReceiverFactory>(name, (sp, _) => new KurrentDBPersistentSubscriptionReceiverFactory(sp, name));
    }
}
