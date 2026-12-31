using Continuum.Orleans.Events;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Catchup;
using Continuum.TypeMapping;

using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;

using Orleans.Configuration;
using Orleans.Runtime;
using Orleans.Storage;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests;

/// <summary>
///     Verifies which connections a stream provider reads, and what it resolves for each of them. Nothing here connects
///     to a server.
/// </summary>
public class StreamProviderConnectionsTests
{
    private const string ProviderName = "test-provider";
    private const string CategoryStream = "$ce-Order";

    private readonly ServiceCollection _services = new();

    public StreamProviderConnectionsTests()
    {
        _services.AddLogging();
        _services.AddOptions<ClusterOptions>().Configure(options => options.ServiceId = "test-service");
    }

    [Fact]
    public void Catch_Up_Has_One_Queue_Per_Connection_In_The_Same_Order_On_Every_Silo()
    {
        AddClients("shared", "dedicated-b", "dedicated-a");
        SetTypeMapper();
        using var services = BuildCatchup();

        Assert.Equal(
        [
            new KurrentDBQueue("dedicated-a/$ce-Order", "dedicated-a", CategoryStream),
            new KurrentDBQueue("dedicated-b/$ce-Order", "dedicated-b", CategoryStream),
            new KurrentDBQueue("shared/$ce-Order", "shared", CategoryStream)
        ], services.GetRequiredKeyedService<IKurrentDBReceiverFactory>(ProviderName).Queues);
    }

    [Fact]
    public void Catch_Up_Reads_A_Database_With_Two_Names_Once()
    {
        AddClients("shared");
        _services.AddKeyedSingleton("alias", CreateClient("shared"));
        SetTypeMapper();
        using var services = BuildCatchup();

        Assert.Equal("shared", Assert.Single(services.GetRequiredKeyedService<IKurrentDBReceiverFactory>(ProviderName).Queues).ConnectionName);
    }

    [Fact]
    public void Catch_Up_Reads_Only_The_Named_Connections()
    {
        AddClients("shared", "dedicated", "checkpoints");
        SetTypeMapper();
        using var services = BuildCatchup("shared", "dedicated");

        Assert.Equal(["dedicated", "shared"], services.GetRequiredKeyedService<IKurrentDBReceiverFactory>(ProviderName).Queues.Select(queue => queue.ConnectionName));
    }

    [Fact]
    public void An_Unregistered_Connection_Is_Rejected()
    {
        AddClients("shared");
        using var services = BuildCatchup("missing");

        var exception = AssertInvalid<KurrentDBCatchupConnectionsValidator>(services);

        Assert.Contains("missing", exception.Message);
    }

    [Fact]
    public void Persistent_Subscriptions_Require_One_Connection()
    {
        AddClients("shared", "dedicated");
        using var services = BuildPersistent();

        var exception = AssertInvalid<KurrentDBPersistentConnectionValidator>(services);

        Assert.Contains("dedicated, shared", exception.Message);
        Assert.Contains(nameof(KurrentDBOptions.ConnectionNames), exception.Message);
    }

    [Fact]
    public void Persistent_Subscriptions_Have_One_Queue_Per_Stream_On_The_Named_Connection()
    {
        AddClients("shared", "dedicated");
        using var services = BuildPersistent("dedicated");

        Assert.Equal(
        [
            new KurrentDBQueue("orders-1", "dedicated", "orders-1"),
            new KurrentDBQueue("orders-0", "dedicated", "orders-0")
        ], services.GetRequiredKeyedService<IKurrentDBReceiverFactory>(ProviderName).Queues);
        services.GetServices<IConfigurationValidator>().OfType<KurrentDBPersistentConnectionValidator>().Single().ValidateConfiguration();
    }

    [Fact]
    public void The_Checkpoint_Store_Is_The_First_One_Found()
    {
        var configured = new FakeCheckpointStore();
        var shared = new FakeCheckpointStore();
        var checkpoints = new FakeCheckpointStore();
        var unkeyed = new FakeCheckpointStore();
        _services.AddKeyedSingleton<ICheckpointStore<ulong>>("shared", shared);
        _services.AddKeyedSingleton<ICheckpointStore<ulong>>("checkpoints", checkpoints);
        _services.AddSingleton<ICheckpointStore<ulong>>(unkeyed);
        using var services = _services.BuildServiceProvider();

        ICheckpointStore<ulong> Resolve(string connectionName, KurrentDBAllStreamCatchupSubscriptionReceiverOptions options)
            => KurrentDBCatchupCheckpointStore.Resolve(services, options, connectionName, ProviderName);

        Assert.Same(configured, Resolve("shared", new() { CheckpointStore = configured, CheckpointConnectionName = "checkpoints" }));
        Assert.Same(checkpoints, Resolve("shared", new() { CheckpointConnectionName = "checkpoints" }));
        Assert.Same(shared, Resolve("shared", new()));
        Assert.Same(unkeyed, Resolve("dedicated", new()));
    }

    // Falling back to another store would silently restart the subscription from the beginning.
    [Fact]
    public void An_Unregistered_Checkpoint_Connection_Is_Rejected()
    {
        _services.AddSingleton<ICheckpointStore<ulong>>(new FakeCheckpointStore());
        using var services = _services.BuildServiceProvider();

        var exception = Assert.Throws<OrleansConfigurationException>(() => KurrentDBCatchupCheckpointStore.Resolve(services,
            new KurrentDBAllStreamCatchupSubscriptionReceiverOptions { CheckpointConnectionName = "missing" }, "shared", ProviderName));

        Assert.Contains("missing", exception.Message);
        Assert.Contains(ProviderName, exception.Message);
    }

    [Fact]
    public void A_Connection_Without_A_Checkpoint_Store_Is_Rejected()
    {
        AddClients("shared", "dedicated");
        _services.AddKeyedSingleton<ICheckpointStore<ulong>>("shared", new FakeCheckpointStore());
        using var services = BuildCatchup();

        var exception = AssertInvalid<KurrentDBCatchupConnectionsValidator>(services);

        Assert.Contains("connection dedicated", exception.Message);
    }

    [Fact]
    public void The_Type_Mapper_Key_Defaults_To_The_Only_Connection()
    {
        AddClients("shared");
        AddTypeMapper("shared");
        using var services = BuildCatchup();

        var options = services.GetOptionsByName<KurrentDBDataAdapterOptions>(ProviderName);

        Assert.Equal("shared", options.TypeMapperKey);
        Assert.Same(services.GetRequiredKeyedService<ITypeMapper>(options.TypeMapKinds.ToTypeMapperKey("shared")), options.TypeMapper);
    }

    [Fact]
    public void The_Type_Mapper_Key_Is_Required_With_Several_Connections()
    {
        AddClients("shared", "dedicated");
        AddTypeMapper("shared");
        using var services = BuildCatchup();

        var exception = AssertInvalid<KurrentDBDataAdapterOptionsValidator>(services);

        Assert.Contains(nameof(KurrentDBDataAdapterOptions.TypeMapperKey), exception.Message);
    }

    [Fact]
    public void Several_Connections_Share_The_Type_Mapper_Of_The_Key()
    {
        AddClients("shared", "dedicated");
        AddTypeMapper("events");
        _services.AddOptions<KurrentDBDataAdapterOptions>(ProviderName).Configure(options => options.TypeMapperKey = "events");
        using var services = BuildCatchup();

        var options = services.GetOptionsByName<KurrentDBDataAdapterOptions>(ProviderName);

        Assert.Same(services.GetRequiredKeyedService<ITypeMapper>(options.TypeMapKinds.ToTypeMapperKey("events")), options.TypeMapper);
        Assert.NotNull(options.GrainStorageSerializer);
    }

    private static KurrentDBClient CreateClient(string host) => new(KurrentDBClientSettings.Create($"kurrentdb://{host}:2113?tls=false"));

    private void AddClients(params string[] names)
    {
        foreach (var name in names)
        {
            _services.AddKeyedSingleton(name, CreateClient(name));
        }
    }

    private void AddTypeMapper(string key)
    {
        _services.AddKeyedSingleton<ITypeMapper>(new KurrentDBDataAdapterOptions().TypeMapKinds.ToTypeMapperKey(key), new FakeTypeMapper());
        _services.AddKeyedSingleton<IGrainStorageSerializer>(key, new FakeSerializer());
    }

    // The catch-up factory writes a checkpoint marker with these when it is created.
    private void SetTypeMapper() => _services.AddOptions<KurrentDBDataAdapterOptions>(ProviderName).Configure(options =>
    {
        var typeMapper = new FakeTypeMapper();
        typeMapper.AddType(typeof(CheckpointMarker), CheckpointMarker.TypeName);
        options.TypeMapper = typeMapper;
        options.GrainStorageSerializer = new FakeSerializer();
    });

    private ServiceProvider BuildCatchup(params string[] connectionNames)
        => Build(configurator => configurator.UseStreamCatchupSubscription(), [CategoryStream], connectionNames);

    private ServiceProvider BuildPersistent(params string[] connectionNames)
        => Build(configurator => configurator.UsePersistentSubscriptions(), ["orders-1", "orders-0"], connectionNames);

    private ServiceProvider Build(Action<ISiloKurrentDBStreamConfigurator> configure, List<string> queues, string[] connectionNames)
    {
        _services.AddOptions<KurrentDBOptions>(ProviderName).Configure(options =>
        {
            options.Name = ProviderName;
            options.Queues = queues;
            options.ConnectionNames = [.. connectionNames];
        });
        configure(new SiloKurrentDBStreamConfigurator(ProviderName, configureServices => configureServices(_services)));
        return _services.BuildServiceProvider();
    }

    private static OrleansConfigurationException AssertInvalid<TValidator>(IServiceProvider services) where TValidator : IConfigurationValidator
    {
        var exception = Assert.Throws<OrleansConfigurationException>(() =>
        {
            foreach (var validator in services.GetServices<IConfigurationValidator>().OfType<TValidator>())
            {
                validator.ValidateConfiguration();
            }
        });
        Assert.Contains(ProviderName, exception.Message);
        return exception;
    }

    private sealed class FakeTypeMapper : TypeMapper;

    private sealed class FakeSerializer : IGrainStorageSerializer
    {
        public BinaryData Serialize<T>(T? input) => BinaryData.FromString("{}");

        public T Deserialize<T>(BinaryData input) => throw new NotSupportedException();
    }

    private sealed class FakeCheckpointStore : ICheckpointStore<ulong>
    {
        public Task<ulong?> GetLastCheckpointAsync(CheckpointKey key, CancellationToken cancellationToken = default) => Task.FromResult<ulong?>(null);

        public Task StoreCheckpointAsync(CheckpointKey key, ulong streamPosition, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
