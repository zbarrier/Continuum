using System.Text.Json;

using Continuum.Hosting;
using Continuum.Hosting.Orleans;
using Continuum.Orleans.KurrentDB;
using Continuum.Streaming.Orleans.KurrentDB.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests.Grains;
using Continuum.TypeMapping;

using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;

using Orleans.Configuration;
using Orleans.Serialization;
using Orleans.Storage;
using Orleans.TestingHost;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests;

/// <summary>
///     Verifies that a provider started after events were saved delivers all of them, including the newest.
/// </summary>
/// <remarks>
///     KurrentDB sends a checkpoint at the newest event's position at the end of catch-up, and the marker made from it
///     must not hide that event. Whether the marker is cached before the event's cursor is opened depends on timing, so
///     this test passing does not prove that on its own; <see cref="KurrentDBCatchupQueueCacheCheckpointMarkerTests" />
///     does.
/// </remarks>
[Collection(ClusterCollection.Name)]
public class ReplayedEventDeliveryTests(ClusterFixture fixture)
{
    private const int StreamCount = 5;

    [Fact]
    public async Task A_New_Provider_Delivers_Every_Stream_That_Has_A_Single_Saved_Event()
    {
        var keys = Enumerable.Range(0, StreamCount).Select(_ => Guid.NewGuid().ToString("N")).ToArray();
        foreach (var key in keys)
        {
            await fixture.Cluster.Client.GetGrain<IReplayChatGrain>(key).SendAsync(new ChatMessage(key, "saved before the provider started", DateTimeOffset.UtcNow));
        }

        var builder = new TestClusterBuilder(1);
        builder.Properties[ClusterFixture.ConnectionStringKey] = fixture.ConnectionString;
        builder.AddSiloBuilderConfigurator<ReplaySiloConfigurations>();
        await using var cluster = builder.Build();
        await cluster.DeployAsync(TestContext.Current.CancellationToken);

        var undelivered = keys.ToHashSet();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (undelivered.Count > 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(250, TestContext.Current.CancellationToken);
            foreach (var key in undelivered.ToArray())
            {
                if ((await cluster.Client.GetGrain<IImplicitChatProjectionGrain>(key).GetAuthors()).Contains(key))
                {
                    undelivered.Remove(key);
                }
            }
        }

        Assert.Empty(undelivered.Select(key => $"stream {Array.IndexOf(keys, key) + 1} of {StreamCount}"));
    }

    private sealed class ReplaySiloConfigurations : ISiloConfigurator
    {
        public void Configure(ISiloBuilder siloBuilder)
        {
            var connectionString = siloBuilder.Configuration[ClusterFixture.ConnectionStringKey]
                ?? throw new InvalidOperationException($"{ClusterFixture.ConnectionStringKey} was not provided to the silo.");

            siloBuilder.Services.AddOptions<MemoryGrainStorageOptions>("MemoryStorageProvider")
                .PostConfigure<Serializer>((options, serializer) => options.GrainStorageSerializer = new OrleansGrainStorageSerializer(serializer));
            siloBuilder.AddMemoryGrainStorage("MemoryStorageProvider");
            siloBuilder.AddMemoryGrainStorage(Constants.PubSubStoreName);

            siloBuilder.AddKurrentDBStreams(Constants.ReplayProviderName, configurator =>
            {
                configurator.ConfigureKurrentDB(ob => ob.Configure(options =>
                {
                    options.ConnectionNames = [Constants.ReplayProviderName];
                    options.Credentials = new KurrentDBSubscriptionCredentialsOptions { UseDefault = true };
                    options.Name = Constants.ReplayProviderName;
                    options.Queues = [KurrentDBStreams.All];
                }));
                configurator.UseAllStreamCatchupSubscription(ob => ob.Configure(options =>
                {
                    options.CheckpointConnectionName = Constants.ReplayProviderName;
                    options.Filter = StreamFilter.Prefix(Constants.ReplayStreamPrefix);
                    options.StartFromNow = false;
                }));
            });

            siloBuilder.Services.AddKeyedSingleton(Constants.ReplayProviderName, (_, _) => new KurrentDBClient(KurrentDBClientSettings.Create(connectionString)));
            siloBuilder.Services.AddKeyedSingleton<ICheckpointStore<ulong>>(Constants.ReplayProviderName, (provider, _) =>
                new KurrentDBCheckpointStore(provider.GetRequiredKeyedService<KurrentDBClient>(Constants.ReplayProviderName)));
            siloBuilder.Services.AddTypeMappedJsonGrainStorageSerializer(Constants.ReplayProviderName);
            siloBuilder.Services.AddDefaultTypeMapAttributeMappers(Constants.ReplayProviderName, TypeMapKinds.DomainEvent | TypeMapKinds.Metadata);
            siloBuilder.Services.AddSingleton(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
    }
}
