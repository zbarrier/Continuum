using Continuum.Hosting;
using Continuum.Hosting.Orleans;
using Continuum.TypeMapping;

using KurrentDB.Client;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Orleans.TestingHost;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests;

/// <summary>
///     Registers the persistent subscription stream provider of <see cref="TestSiloConfigurations" /> on the cluster client.
/// </summary>
public class TestClientConfigurations : IClientBuilderConfigurator
{
    public void Configure(IConfiguration configuration, IClientBuilder clientBuilder)
    {
        var connectionString = configuration[ClusterFixture.ConnectionStringKey]
            ?? throw new InvalidOperationException($"{ClusterFixture.ConnectionStringKey} was not provided to the client.");

        clientBuilder.AddKurrentDBStreams(Constants.StreamProviderName, options => options.Queues = [Constants.StreamProviderQueue]);

        clientBuilder.Services.AddKeyedSingleton(Constants.StreamProviderName, (_, _) => new KurrentDBClient(KurrentDBClientSettings.Create(connectionString)));
        clientBuilder.Services.AddTypeMappedJsonGrainStorageSerializer(Constants.StreamProviderName);
        clientBuilder.Services.AddDefaultTypeMapAttributeMappers(Constants.StreamProviderName, TypeMapKinds.DomainEvent);
    }
}
