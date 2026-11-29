using Continuum.Hosting;
using Continuum.TypeMapping;

using ManagedCode.Orleans.Identity.Server.Extensions;

using Orleans.TestingHost;

namespace GetRDone.Organizations.Grains.Tests;

public sealed class OrganizationsSiloConfigurator : ISiloConfigurator
{
    public void Configure(ISiloBuilder siloBuilder)
    {
        siloBuilder.AddMemoryGrainStorageAsDefault();
        siloBuilder.AddLogStorageBasedLogConsistencyProvider("EventLog");

        siloBuilder.AddOrleansIdentity();

        siloBuilder.Services.AddDefaultTypeMapAttributeMappers("kurrentdb", TypeMapKinds.DomainEvent);
    }
}

public sealed class OrganizationsCluster : IAsyncLifetime
{
    public TestCluster Cluster { get; } = new TestClusterBuilder(1)
        .AddSiloBuilderConfigurator<OrganizationsSiloConfigurator>()
        .Build();

    public async ValueTask InitializeAsync() => await Cluster.DeployAsync();
    public async ValueTask DisposeAsync() => await Cluster.StopAllSilosAsync();
}
