using Microsoft.Extensions.DependencyInjection;

using Orleans.Configuration;
using Orleans.Runtime;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Catchup;

/// <summary>
///     Finds the checkpoint store for a connection read by a catch-up stream provider.
/// </summary>
internal static class KurrentDBCatchupCheckpointStore
{
    /// <summary>
    ///     Returns the configured store, the one keyed by the checkpoint connection, the one keyed by the connection being
    ///     read, or the default one, whichever is found first.
    /// </summary>
    /// <exception cref="OrleansConfigurationException">There is no store for the connection.</exception>
    public static ICheckpointStore<ulong> Resolve(IServiceProvider serviceProvider, KurrentDBCatchupSubscriptionReceiverOptions options, string connectionName, string providerName)
    {
        if (options.CheckpointStore is not null)
        {
            return options.CheckpointStore;
        }
        if (!string.IsNullOrWhiteSpace(options.CheckpointConnectionName))
        {
            return serviceProvider.GetKeyedService<ICheckpointStore<ulong>>(options.CheckpointConnectionName)
                ?? throw new OrleansConfigurationException($"No checkpoint store is registered for the {nameof(KurrentDBCatchupSubscriptionReceiverOptions.CheckpointConnectionName)} '{options.CheckpointConnectionName}' of KurrentDB stream provider {providerName}.");
        }
        return serviceProvider.GetKeyedService<ICheckpointStore<ulong>>(connectionName)
            ?? serviceProvider.GetService<ICheckpointStore<ulong>>()
            ?? throw new OrleansConfigurationException($"No checkpoint store was found for KurrentDB stream provider {providerName} on connection {connectionName}. Register one keyed by that connection, such as with AddKurrentDBCheckpointStore, register a default one, or set {nameof(KurrentDBCatchupSubscriptionReceiverOptions.CheckpointConnectionName)}.");
    }
}
