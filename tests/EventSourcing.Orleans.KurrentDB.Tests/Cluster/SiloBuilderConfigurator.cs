using System.Text.Json;

using Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Ledgers;
using Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Snacks;
using Continuum.Hosting;
using Continuum.Hosting.Orleans;
using Continuum.Orleans.KurrentDB;
using Continuum.TypeMapping;

using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Orleans.Configuration;
using Orleans.Storage;
using Orleans.TestingHost;

namespace Continuum.EventSourcing.Orleans.KurrentDB.Tests.Cluster;

public class TestSiloConfigurations : ISiloConfigurator
{
    public void Configure(ISiloBuilder sb)
    {
        sb.AddKurrentDBBasedLogConsistencyProviderAsDefault(options =>
          {
              options.ConnectionName = "journaledGrainLog";
              new KurrentDBCredentialsOptions()
              {
                  UseDefault = true,
              };
          });

        sb.ConfigureServices(services => 
        {
            // Only grains with snapshots need grain storage.
            services.AddKeyedSingleton<IGrainStorage, SnapshotTestStorage>(SnapshotTestStorage.Name);

            services.AddKeyedSingleton<KurrentDBClient>("journaledGrainLog", (provider, ctx) =>
            {
                var connectionString = sb.Configuration[ClusterFixture.ConnectionStringKey]
                    ?? throw new InvalidOperationException($"{ClusterFixture.ConnectionStringKey} was not provided to the silo.");
                var clientSettings = KurrentDBClientSettings.Create(connectionString);
                return new KurrentDBClient(clientSettings);
            });

            services.AddDefaultTypeMapAttributeMappers("journaledGrainLog", TypeMapKinds.DomainEvent | TypeMapKinds.Metadata);
            services.AddTypeMappedJsonGrainStorageSerializer("journaledGrainLog");
        });
    }
}
