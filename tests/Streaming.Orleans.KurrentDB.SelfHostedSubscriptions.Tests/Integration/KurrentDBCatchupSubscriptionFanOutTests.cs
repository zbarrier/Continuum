using System.Collections.Concurrent;
using System.Text;

using Continuum.Orleans.Hosting;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Diagnostics;

using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Orleans.Runtime;

using static Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Tests.Integration.KurrentDBCatchupSubscriptionIntegrationTests;

namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Tests.Integration;

/// <summary>
/// Runs a subscription registered once in a host with several KurrentDB connections, to verify that it reads each
/// database with its own instance, handler and checkpoint, and that the connections do not affect each other.
/// </summary>
[Collection(KurrentDBCollection.Name)]
public class KurrentDBCatchupSubscriptionFanOutTests(KurrentDBFixture fixture)
{
    private const string Shared = "shared";
    private const string Dedicated = "dedicated";
    private const string EventType = "test-event";
    private static readonly string Name = FanOutCatchupSubscription.Name;

    private readonly HandledEvents _handled = new() { StreamName = $"test-{Guid.NewGuid():N}" };
    private readonly InMemoryCheckpointStore _checkpointStore = new();
    private readonly CapturingLoggerProvider _logs = new();

    [Fact]
    public async Task Runs_on_every_connection_with_its_own_handler_and_checkpoint()
    {
        await AppendAsync(fixture.ConnectionString, "shared-0", "shared-1");
        await AppendAsync(fixture.SecondConnectionString, "dedicated-0", "dedicated-1", "dedicated-2");
        using var host = CreateHost((Shared, fixture.ConnectionString), (Dedicated, fixture.SecondConnectionString));

        await host.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => _handled.On(Shared).Count == 2 && _handled.On(Dedicated).Count == 3);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["shared-0", "shared-1"], _handled.On(Shared));
        Assert.Equal(["dedicated-0", "dedicated-1", "dedicated-2"], _handled.On(Dedicated));
        Assert.Equal(2, _handled.Handlers.Distinct().Count());
        Assert.Equal(1UL, _checkpointStore.Checkpoints[new CheckpointKey(Shared, Name, "0")]);
        Assert.Equal(2UL, _checkpointStore.Checkpoints[new CheckpointKey(Dedicated, Name, "0")]);
    }

    [Fact]
    public async Task Resumes_each_connection_from_its_own_checkpoint()
    {
        await AppendAsync(fixture.ConnectionString, "shared-0", "shared-1");
        await AppendAsync(fixture.SecondConnectionString, "dedicated-0", "dedicated-1");
        _checkpointStore.Checkpoints[new CheckpointKey(Shared, Name, "0")] = 0;
        using var host = CreateHost((Shared, fixture.ConnectionString), (Dedicated, fixture.SecondConnectionString));

        await host.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => _handled.On(Shared).Count == 1 && _handled.On(Dedicated).Count == 2);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["shared-1"], _handled.On(Shared));
        Assert.Equal(["dedicated-0", "dedicated-1"], _handled.On(Dedicated));
    }

    [Fact]
    public async Task A_connection_that_fails_leaves_the_others_running()
    {
        await AppendAsync(fixture.ConnectionString, "shared-0");
        await AppendAsync(fixture.SecondConnectionString, "dedicated-0");
        _handled.FailingConnection = Dedicated;
        using var host = CreateHost((Shared, fixture.ConnectionString), (Dedicated, fixture.SecondConnectionString));
        var registry = host.Services.GetRequiredService<KurrentDBCatchupSubscriptionStatusRegistry>();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => registry.TryGetStatus(Name, Dedicated, out var status) && status!.State == KurrentDBCatchupSubscriptionState.Faulted);
        await AppendAsync(fixture.ConnectionString, StreamState.StreamRevision(0), "shared-1");
        await WaitUntilAsync(() => _handled.On(Shared).Count == 2);

        Assert.True(registry.TryGetStatus(Name, Shared, out var shared));
        Assert.Equal(KurrentDBCatchupSubscriptionState.Running, shared!.State);
        Assert.False(host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested);
        await host.StopAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(new CheckpointKey(Dedicated, Name, "0"), _checkpointStore.Checkpoints.Keys);
    }

    [Fact]
    public async Task A_second_name_for_the_same_database_is_ignored()
    {
        await AppendAsync(fixture.ConnectionString, "shared-0", "shared-1");
        using var host = CreateHost((Shared, fixture.ConnectionString), ("alias", fixture.ConnectionString));

        await host.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => _handled.On(Shared).Count == 2);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Empty(_handled.On("alias"));
        Assert.Single(_handled.Handlers.Distinct());
        Assert.Contains(_logs.Messages, message => message.StartsWith("Ignoring KurrentDB connection 'alias'", StringComparison.Ordinal));
    }

    // The subscription reads a derived options type, which the host must also honor when it picks the connections.
    [Fact]
    public async Task Runs_only_on_the_connections_it_is_limited_to()
    {
        await AppendAsync(fixture.ConnectionString, "shared-0");
        await AppendAsync(fixture.SecondConnectionString, "dedicated-0");
        using var host = CreateHost(options => options.ConnectionNames = [Dedicated],
            (Shared, fixture.ConnectionString), (Dedicated, fixture.SecondConnectionString));

        await host.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => _handled.On(Dedicated).Count == 1);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Empty(_handled.On(Shared));
        Assert.Single(_handled.Handlers.Distinct());
    }

    [Fact]
    public async Task A_disabled_subscription_creates_no_instance()
    {
        using var host = CreateHost(options => options.Enabled = false, (Shared, fixture.ConnectionString));

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Empty(_handled.Handlers);
        Assert.Contains($"Subscription '{Name}' is disabled.", _logs.Messages);
    }

    [Fact]
    public async Task An_invalid_stream_name_stops_the_host()
    {
        _handled.StreamName = KurrentDBStreams.All;
        using var host = CreateHost((Shared, fixture.ConnectionString));
        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => lifetime.ApplicationStopping.IsCancellationRequested);
    }

    [Fact]
    public async Task An_unregistered_connection_fails_the_start_of_the_host()
    {
        using var host = CreateHost(options => options.ConnectionNames = ["missing"], (Shared, fixture.ConnectionString));

        var exception = await Assert.ThrowsAsync<OrleansConfigurationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains("missing", exception.Message);
    }

    private IHost CreateHost(params (string Name, string ConnectionString)[] connections) => CreateHost(_ => { }, connections);

    private IHost CreateHost(Action<FanOutOptions> configure, params (string Name, string ConnectionString)[] connections)
    {
        var typeMapper = new TestTypeMapper();
        typeMapper.AddType(typeof(string), EventType);

        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services.AddLogging(logging => logging.AddProvider(_logs));
        builder.Services.AddSingleton(_handled);
        builder.Services.AddScoped<FanOutHandler>();
        foreach (var (name, connectionString) in connections)
        {
            builder.Services.AddKeyedSingleton(name, (_, _) => new KurrentDBClient(KurrentDBClientSettings.Create(connectionString)));
        }
        builder.Services.Configure<FanOutOptions>(Name, options =>
        {
            options.CheckpointStore = _checkpointStore;
            options.GrainStorageSerializer = new Utf8StringSerializer();
            options.TypeMapper = typeMapper;
            configure(options);
        });
        builder.AddKurrentDBStreamCatchupSubscription(FanOutCatchupSubscription.Info);
        return builder.Build();
    }

    private Task AppendAsync(string connectionString, params string[] events) => AppendAsync(connectionString, StreamState.NoStream, events);

    private async Task AppendAsync(string connectionString, StreamState expectedState, params string[] events)
    {
        await using var client = new KurrentDBClient(KurrentDBClientSettings.Create(connectionString));
        await client.AppendToStreamAsync(_handled.StreamName, expectedState,
            events.Select(e => new EventData(Uuid.NewUuid(), EventType, Encoding.UTF8.GetBytes(e))).ToList(),
            cancellationToken: TestContext.Current.CancellationToken);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!condition())
        {
            await Task.Delay(50, timeout.Token);
        }
    }

    public sealed class FanOutOptions : KurrentDBCatchupSubscriptionOptions;

    public sealed class HandledEvents
    {
        private readonly ConcurrentQueue<(string ConnectionName, string Event)> _events = new();

        public required string StreamName { get; set; }
        public string? FailingConnection { get; set; }
        public ConcurrentQueue<FanOutHandler> Handlers { get; } = new();

        public void Add(string connectionName, string e) => _events.Enqueue((connectionName, e));

        public List<string> On(string connectionName) => _events.Where(e => e.ConnectionName == connectionName).Select(e => e.Event).ToList();
    }

    public sealed class FanOutHandler
    {
        private readonly KurrentDBSubscriptionContext _context;
        private readonly HandledEvents _handled;

        public FanOutHandler(KurrentDBSubscriptionContext context, HandledEvents handled)
        {
            _context = context;
            _handled = handled;
            handled.Handlers.Enqueue(this);
        }

        public Task HandleAsync(List<IStreamedEvent<object>> streamEvents)
        {
            if (_context.ConnectionName == _handled.FailingConnection)
            {
                throw new InvalidOperationException("The handler rejected the batch.");
            }
            foreach (var streamEvent in streamEvents)
            {
                _handled.Add(_context.ConnectionName, (string)streamEvent.Event);
            }
            return Task.CompletedTask;
        }
    }

    public sealed class FanOutCatchupSubscription(IServiceProvider serviceProvider, FanOutHandler handler, HandledEvents handled)
        : KurrentDBStreamCatchupSubscription<FanOutCatchupSubscription, FanOutOptions>(serviceProvider)
    {
        public override string StreamName => handled.StreamName;

        protected override Task OnNextBatchAsync(List<IStreamedEvent<object>> streamEvents) => handler.HandleAsync(streamEvents);
    }
}
