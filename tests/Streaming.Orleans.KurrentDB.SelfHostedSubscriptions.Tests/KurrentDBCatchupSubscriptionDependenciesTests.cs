using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Diagnostics;

using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;

using Orleans.Runtime;

using static Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Tests.Integration.KurrentDBCatchupSubscriptionIntegrationTests;

namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Tests;

/// <summary>
/// Verifies which checkpoint store a subscription uses for the connection it reads from.
/// </summary>
public class KurrentDBCatchupSubscriptionDependenciesTests
{
    private const string ConnectionName = "dedicated";

    private static readonly CheckpointKey Key = new(ConnectionName, ProbeCatchupSubscription.Name, "0");

    [Theory]
    [InlineData("central", 3UL)]
    [InlineData(null, 2UL)]
    public async Task Uses_the_named_store_before_the_one_of_its_connection(string? checkpointConnectionName, ulong expected)
    {
        await using var services = CreateServices(services =>
        {
            services.AddSingleton(StoreAt(1));
            services.AddKeyedSingleton(ConnectionName, StoreAt(2));
            services.AddKeyedSingleton("central", StoreAt(3));
        }, options => options.CheckpointConnectionName = checkpointConnectionName);

        Assert.Equal(expected, await new ProbeCatchupSubscription(services).GetCheckpointAsync());
    }

    [Fact]
    public async Task Uses_the_default_store_when_its_connection_has_none()
    {
        await using var services = CreateServices(services =>
        {
            services.AddSingleton(StoreAt(1));
            services.AddKeyedSingleton("shared", StoreAt(2));
        });

        Assert.Equal(1UL, await new ProbeCatchupSubscription(services).GetCheckpointAsync());
    }

    [Fact]
    public async Task Uses_the_store_set_in_the_options_before_any_registered_one()
    {
        await using var services = CreateServices(services => services.AddKeyedSingleton(ConnectionName, StoreAt(2)),
            options => options.CheckpointStore = StoreAt(4));

        Assert.Equal(4UL, await new ProbeCatchupSubscription(services).GetCheckpointAsync());
    }

    [Fact]
    public async Task Fails_with_the_connection_name_when_there_is_no_checkpoint_store()
    {
        await using var services = CreateServices(_ => { });

        var exception = Assert.Throws<OrleansConfigurationException>(() => new ProbeCatchupSubscription(services));

        Assert.Contains(ConnectionName, exception.Message);
        Assert.Contains(ProbeCatchupSubscription.Name, exception.Message);
    }

    private static ICheckpointStore<ulong> StoreAt(ulong position)
    {
        var store = new InMemoryCheckpointStore();
        store.Checkpoints[Key] = position;
        return store;
    }

    private static ServiceProvider CreateServices(Action<IServiceCollection> register, Action<KurrentDBCatchupSubscriptionOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new KurrentDBSubscriptionContext(ConnectionName));
        services.AddSingleton<KurrentDBCatchupSubscriptionStatusRegistry>();
        services.AddSingleton(sp => new KurrentDBCatchupSubscriptionMetrics(sp.GetRequiredService<KurrentDBCatchupSubscriptionStatusRegistry>()));
        services.AddKeyedSingleton(ConnectionName, (_, _) => new KurrentDBClient(KurrentDBClientSettings.Create("kurrentdb://localhost:2113?tls=false")));
        services.Configure<KurrentDBCatchupSubscriptionOptions>(ProbeCatchupSubscription.Name, options =>
        {
            options.GrainStorageSerializer = new Utf8StringSerializer();
            options.TypeMapper = new TestTypeMapper();
            configure?.Invoke(options);
        });
        register(services);
        return services.BuildServiceProvider();
    }

    private sealed class ProbeCatchupSubscription(IServiceProvider serviceProvider)
        : KurrentDBStreamCatchupSubscription<ProbeCatchupSubscription, KurrentDBCatchupSubscriptionOptions>(serviceProvider)
    {
        public override string StreamName => "probe";

        public Task<ulong?> GetCheckpointAsync() => _checkpointMonitor.GetLastCheckpointAsync(TestContext.Current.CancellationToken);

        protected override Task OnNextBatchAsync(List<IStreamedEvent<object>> streamEvents) => Task.CompletedTask;
    }
}
