using Microsoft.Extensions.DependencyInjection;
using Orleans.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider;

namespace Orleans.Hosting;

/// <summary>
///     Configuration object for a cluster client using the KurrentDB stream provider.
/// </summary>
public class ClusterClientKurrentDBStreamConfigurator : ClusterClientPersistentStreamConfigurator, IClusterClientKurrentDBStreamConfigurator
{
    /// <summary>
    ///     Constructs a new <see cref="ClusterClientKurrentDBStreamConfigurator" /> object.
    /// </summary>
    /// <param name="name">The name of the stream provider to configure.</param>
    /// <param name="builder">The client builder.</param>
    public ClusterClientKurrentDBStreamConfigurator(string name, IClientBuilder builder)
        : base(name, builder, KurrentDBQueueAdapterFactory.Create)
    {
        // A client never runs receivers, and catch-up providers are read only, so the persistent strategy is the only
        // one a client has a use for.
        builder.ConfigureServices(services => services.AddKurrentDBStreamCore(name).AddKurrentDBPersistentSubscriptionStrategy(name));
    }
}
