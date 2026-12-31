using Continuum.Streaming.Orleans.KurrentDB.StreamProvider;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Catchup;

using Microsoft.Extensions.DependencyInjection;

namespace Orleans.Configuration;

/// <summary>
///     Validates that every connection a catch-up stream provider reads is registered and has a checkpoint store.
/// </summary>
internal sealed class KurrentDBCatchupConnectionsValidator(IServiceProvider serviceProvider, KurrentDBCatchupSubscriptionReceiverOptions options, string name) : IConfigurationValidator
{
    /// <inheritdoc />
    public void ValidateConfiguration()
    {
        foreach (var connectionName in serviceProvider.GetRequiredKeyedService<KurrentDBStreamConnections>(name).Names)
        {
            KurrentDBCatchupCheckpointStore.Resolve(serviceProvider, options, connectionName, name);
        }
    }
}

/// <summary>
///     Validates that a persistent subscription stream provider uses exactly one registered connection.
/// </summary>
internal sealed class KurrentDBPersistentConnectionValidator(IServiceProvider serviceProvider, string name) : IConfigurationValidator
{
    /// <inheritdoc />
    public void ValidateConfiguration() => _ = serviceProvider.GetRequiredKeyedService<KurrentDBStreamConnections>(name).Single;
}
