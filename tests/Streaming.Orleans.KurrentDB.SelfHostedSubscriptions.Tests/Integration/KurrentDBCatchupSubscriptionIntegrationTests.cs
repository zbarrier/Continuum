using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Diagnostics;
using Continuum.Streams;
using Continuum.TypeMapping;

using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

using Orleans.Storage;

namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Tests.Integration;

/// <summary>
/// Runs catch-up subscriptions against a real KurrentDB to verify checkpointing while running and on shutdown, resuming
/// from the stored checkpoint, retrying transient failures, isolation of a terminal failure to its own subscription, and
/// redelivery of the failed batch after a restart.
/// </summary>
[Collection(KurrentDBCollection.Name)]
public class KurrentDBCatchupSubscriptionIntegrationTests(KurrentDBFixture fixture)
{
    private const string ConnectionName = "kurrentdb";
    private const string EventType = "test-event";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Flushes_the_processed_position_on_shutdown()
    {
        await using var harness = CreateHarness();
        var stream = await AppendAsync(3);
        harness.Settings.Streams[FirstCatchupSubscription.Name] = stream;

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.Settings.Received(FirstCatchupSubscription.Name).Count == 3);

        // The default cadence commits after 10,000 events or 20 seconds, so nothing is stored yet.
        Assert.False(harness.CheckpointStore.Positions.ContainsKey(FirstCatchupSubscription.Name));

        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2UL, harness.CheckpointStore.Positions[FirstCatchupSubscription.Name]);
        Assert.True(harness.Registry.TryGetStatus(FirstCatchupSubscription.Name, ConnectionName, out var status));
        Assert.Equal(KurrentDBCatchupSubscriptionState.Stopped, status!.State);
    }

    [Fact]
    public async Task A_terminal_failure_stops_only_its_subscription_and_is_redelivered_after_restart()
    {
        await using var harness = CreateHarness();
        harness.Settings.Streams[FirstCatchupSubscription.Name] = await AppendAsync(2);
        harness.Settings.Streams[SecondCatchupSubscription.Name] = await AppendAsync(2);
        harness.Settings.Failing.Add(FirstCatchupSubscription.Name);

        var failing = new FirstCatchupSubscription(harness.Services);
        var healthy = new SecondCatchupSubscription(harness.Services);
        await failing.StartAsync(TestContext.Current.CancellationToken);
        await healthy.StartAsync(TestContext.Current.CancellationToken);

        await WaitUntilAsync(() => harness.Registry.TryGetStatus(FirstCatchupSubscription.Name, ConnectionName, out var s) && s!.State == KurrentDBCatchupSubscriptionState.Faulted);
        await WaitUntilAsync(() => harness.Settings.Received(SecondCatchupSubscription.Name).Count == 2);

        Assert.True(harness.Registry.TryGetStatus(SecondCatchupSubscription.Name, ConnectionName, out var healthyStatus));
        Assert.Equal(KurrentDBCatchupSubscriptionState.Running, healthyStatus!.State);

        var health = await harness.CheckHealthAsync();
        Assert.Equal(HealthStatus.Unhealthy, health.Status);
        Assert.Contains(FirstCatchupSubscription.Name, health.Description);
        Assert.IsType<InvalidOperationException>(health.Exception);

        await failing.StopAsync(TestContext.Current.CancellationToken);
        await healthy.StopAsync(TestContext.Current.CancellationToken);

        Assert.False(harness.CheckpointStore.Positions.ContainsKey(FirstCatchupSubscription.Name));
        Assert.Equal(1UL, harness.CheckpointStore.Positions[SecondCatchupSubscription.Name]);

        // A restarted worker gets a fresh registry, and the fixed handler receives the failed batch again.
        await using var restarted = CreateHarness(harness.CheckpointStore);
        restarted.Settings.Streams[FirstCatchupSubscription.Name] = harness.Settings.Streams[FirstCatchupSubscription.Name];
        var recovered = new FirstCatchupSubscription(restarted.Services);
        await recovered.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => restarted.Settings.Received(FirstCatchupSubscription.Name).Count == 2);
        await recovered.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["event-0", "event-1"], restarted.Settings.Received(FirstCatchupSubscription.Name));
        Assert.Equal(1UL, restarted.CheckpointStore.Positions[FirstCatchupSubscription.Name]);
        Assert.Equal(HealthStatus.Healthy, (await restarted.CheckHealthAsync()).Status);
    }

    [Fact]
    public async Task A_disabled_subscription_does_not_read_its_stream()
    {
        await using var harness = CreateHarness(enabled: false);
        harness.Settings.Streams[FirstCatchupSubscription.Name] = await AppendAsync(2);

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.Empty(harness.Settings.Received(FirstCatchupSubscription.Name));
        Assert.False(harness.Registry.TryGetStatus(FirstCatchupSubscription.Name, ConnectionName, out _));
        Assert.Contains(harness.Logs.Messages, m => m == $"Subscription '{FirstCatchupSubscription.Name}' on connection '{ConnectionName}' is disabled.");
    }

    [Fact]
    public async Task Waits_for_a_stream_that_does_not_exist_yet()
    {
        await using var harness = CreateHarness();
        var stream = $"test-{Guid.NewGuid():N}";
        harness.Settings.Streams[FirstCatchupSubscription.Name] = stream;

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.Logs.Messages.Any(m => m.Contains("has caught up")));

        Assert.True(harness.Registry.TryGetStatus(FirstCatchupSubscription.Name, ConnectionName, out var status));
        Assert.Equal(KurrentDBCatchupSubscriptionState.Running, status!.State);

        await AppendAsync(2, stream);
        await WaitUntilAsync(() => harness.Settings.Received(FirstCatchupSubscription.Name).Count == 2);
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["event-0", "event-1"], harness.Settings.Received(FirstCatchupSubscription.Name));
    }

    [Fact]
    public async Task A_transient_failure_is_retried_until_the_batch_succeeds()
    {
        await using var harness = CreateHarness(configure: options =>
        {
            options.RetryOptions.BaseDelay = TimeSpan.FromMilliseconds(50);
            options.RetryOptions.MaxDelay = TimeSpan.FromMilliseconds(200);
        });
        harness.Settings.Streams[FirstCatchupSubscription.Name] = await AppendAsync(2);
        harness.Settings.TransientFailing[FirstCatchupSubscription.Name] = true;

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.State(FirstCatchupSubscription.Name) == KurrentDBCatchupSubscriptionState.Retrying);

        var degraded = await harness.CheckHealthAsync();
        Assert.Equal(HealthStatus.Degraded, degraded.Status);
        Assert.Contains(FirstCatchupSubscription.Name, degraded.Description);
        Assert.Empty(harness.Settings.Received(FirstCatchupSubscription.Name));

        harness.Settings.TransientFailing[FirstCatchupSubscription.Name] = false;
        await WaitUntilAsync(() => harness.Settings.Received(FirstCatchupSubscription.Name).Count == 2);
        await WaitUntilAsync(() => harness.State(FirstCatchupSubscription.Name) == KurrentDBCatchupSubscriptionState.Running);

        Assert.Equal(HealthStatus.Healthy, (await harness.CheckHealthAsync()).Status);

        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["event-0", "event-1"], harness.Settings.Received(FirstCatchupSubscription.Name));
        Assert.Equal(1UL, harness.CheckpointStore.Positions[FirstCatchupSubscription.Name]);
        Assert.Equal(KurrentDBCatchupSubscriptionState.Stopped, harness.State(FirstCatchupSubscription.Name));
    }

    [Fact]
    public async Task Commits_the_checkpoint_while_running_once_the_event_threshold_is_reached()
    {
        await using var harness = CreateHarness(configure: options => options.CheckpointMonitorOptions.MaxEventsBeforeCommit = 2);
        harness.Settings.Streams[FirstCatchupSubscription.Name] = await AppendAsync(4);

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.Settings.Received(FirstCatchupSubscription.Name).Count == 4);
        await WaitUntilAsync(() => harness.CheckpointStore.Positions.ContainsKey(FirstCatchupSubscription.Name));

        // Committed by the event threshold before shutdown, not by the flush on stop.
        Assert.Equal(KurrentDBCatchupSubscriptionState.Running, harness.State(FirstCatchupSubscription.Name));

        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3UL, harness.CheckpointStore.Positions[FirstCatchupSubscription.Name]);
    }

    [Fact]
    public async Task Resumes_after_the_stored_checkpoint_on_restart()
    {
        await using var harness = CreateHarness();
        var stream = await AppendAsync(2);
        harness.Settings.Streams[FirstCatchupSubscription.Name] = stream;

        var first = new FirstCatchupSubscription(harness.Services);
        await first.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.Settings.Received(FirstCatchupSubscription.Name).Count == 2);
        await first.StopAsync(TestContext.Current.CancellationToken);

        await AppendAsync(2, stream, start: 2, expectedRevision: 1);

        await using var restarted = CreateHarness(harness.CheckpointStore);
        restarted.Settings.Streams[FirstCatchupSubscription.Name] = stream;
        var second = new FirstCatchupSubscription(restarted.Services);
        await second.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => restarted.Settings.Received(FirstCatchupSubscription.Name).Count == 2);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await second.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["event-2", "event-3"], restarted.Settings.Received(FirstCatchupSubscription.Name));
        Assert.Equal(3UL, restarted.CheckpointStore.Positions[FirstCatchupSubscription.Name]);
    }

    [Fact]
    public async Task A_category_subscription_receives_every_tenant_and_parses_tenant_qualified_stream_names()
    {
        await using var harness = CreateHarness();
        var category = $"order{Guid.NewGuid():N}";
        var key = Guid.NewGuid().ToString();
        var acme = await AppendAsync(1, $"{category}-acme|{key}");
        var contoso = await AppendAsync(1, $"{category}-contoso|{key}");
        var untenanted = await AppendAsync(1, $"{category}-{key}");
        await AppendAsync(1);
        harness.Settings.Filters[FilteredAllCatchupSubscription.Name] = StreamFilter.Prefix($"{category}-");

        var subscription = new FilteredAllCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.Settings.ReceivedStreams(FilteredAllCatchupSubscription.Name).Count == 3);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        var streams = harness.Settings.ReceivedStreams(FilteredAllCatchupSubscription.Name).OrderBy(s => s.TenantId ?? string.Empty, StringComparer.Ordinal).ToList();
        Assert.Equal([untenanted, acme, contoso], streams.Select(s => s.Value));
        Assert.All(streams, s => Assert.Equal(category, s.Category));
        Assert.All(streams, s => Assert.Equal(key, s.Key));
        Assert.Equal([null, "acme", "contoso"], streams.Select(s => s.TenantId));
    }

    [Fact]
    public async Task A_stream_of_links_delivers_the_linked_events()
    {
        await using var harness = CreateHarness();
        var source = await AppendAsync(3);
        var links = $"links-{Guid.NewGuid():N}";
        await using (var client = new KurrentDBClient(KurrentDBClientSettings.Create(fixture.ConnectionString)))
        {
            var linkEvents = Enumerable.Range(0, 3)
                .Select(i => new EventData(Uuid.NewUuid(), "$>", Encoding.UTF8.GetBytes($"{i}@{source}")))
                .ToList();
            await client.AppendToStreamAsync(links, StreamState.NoStream, linkEvents, cancellationToken: TestContext.Current.CancellationToken);
        }
        harness.Settings.Streams[FirstCatchupSubscription.Name] = links;

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.Settings.Received(FirstCatchupSubscription.Name).Count == 3);
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["event-0", "event-1", "event-2"], harness.Settings.Received(FirstCatchupSubscription.Name));
        Assert.All(harness.Settings.ReceivedStreams(FirstCatchupSubscription.Name), s => Assert.Equal(source, s.Value));
        Assert.Equal(2UL, harness.CheckpointStore.Positions[FirstCatchupSubscription.Name]);
    }

    [Fact]
    public async Task Starting_from_now_skips_existing_events_and_commits_the_starting_position()
    {
        await using var harness = CreateHarness(configure: options => options.StartFromNow = true);
        var stream = await AppendAsync(2);
        harness.Settings.Streams[FirstCatchupSubscription.Name] = stream;

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.CheckpointStore.Positions.ContainsKey(FirstCatchupSubscription.Name));
        Assert.Equal(1UL, harness.CheckpointStore.Positions[FirstCatchupSubscription.Name]);

        await AppendAsync(1, stream, start: 2, expectedRevision: 1);
        await WaitUntilAsync(() => harness.Settings.Received(FirstCatchupSubscription.Name).Count == 1);
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["event-2"], harness.Settings.Received(FirstCatchupSubscription.Name));
        Assert.Equal(2UL, harness.CheckpointStore.Positions[FirstCatchupSubscription.Name]);
    }

    [Fact]
    public async Task Starting_from_now_on_a_missing_stream_reads_it_from_its_first_event()
    {
        await using var harness = CreateHarness(configure: options => options.StartFromNow = true);
        var stream = $"test-{Guid.NewGuid():N}";
        harness.Settings.Streams[FirstCatchupSubscription.Name] = stream;

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.CheckpointStore.Positions.ContainsKey(FirstCatchupSubscription.Name));
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        // A restart before the first regular commit must still read the stream from its beginning.
        await AppendAsync(2, stream);
        await using var restarted = CreateHarness(harness.CheckpointStore, configure: options => options.StartFromNow = true);
        restarted.Settings.Streams[FirstCatchupSubscription.Name] = stream;
        var resumed = new FirstCatchupSubscription(restarted.Services);
        await resumed.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => restarted.Settings.Received(FirstCatchupSubscription.Name).Count == 2);
        await resumed.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["event-0", "event-1"], restarted.Settings.Received(FirstCatchupSubscription.Name));
    }

    [Fact]
    public async Task An_unknown_event_type_halts_the_subscription_without_checkpointing_past_it()
    {
        await using var harness = CreateHarness();
        var stream = await AppendAsync(1);
        await AppendAsync(1, stream, start: 1, expectedRevision: 0, eventType: "unknown-event");
        await AppendAsync(1, stream, start: 2, expectedRevision: 1);
        harness.Settings.Streams[FirstCatchupSubscription.Name] = stream;

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.State(FirstCatchupSubscription.Name) == KurrentDBCatchupSubscriptionState.Faulted);
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain("event-2", harness.Settings.Received(FirstCatchupSubscription.Name));
        Assert.True(!harness.CheckpointStore.Positions.TryGetValue(FirstCatchupSubscription.Name, out var position) || position < 1);
    }

    [Fact]
    public async Task An_unknown_event_type_is_skipped_when_configured()
    {
        await using var harness = CreateHarness(configure: options => options.UnknownEventTypeBehavior = UnknownEventTypeBehavior.Skip);
        var stream = await AppendAsync(1);
        await AppendAsync(1, stream, start: 1, expectedRevision: 0, eventType: "unknown-event");
        await AppendAsync(1, stream, start: 2, expectedRevision: 1);
        harness.Settings.Streams[FirstCatchupSubscription.Name] = stream;

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.Settings.Received(FirstCatchupSubscription.Name).Count == 2);
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["event-0", "event-2"], harness.Settings.Received(FirstCatchupSubscription.Name));
        Assert.Equal(2UL, harness.CheckpointStore.Positions[FirstCatchupSubscription.Name]);
    }

    [Fact]
    public async Task A_batch_of_one_append_is_traced_in_the_trace_it_was_appended_in()
    {
        var stopped = new ConcurrentQueue<Activity>();
        using var source = new ActivitySource($"test-{Guid.NewGuid():N}");
        using var listener = ListenToAppendsAndBatches(source, stopped);
        await using var harness = CreateHarness();
        ActivityTraceId traceId;
        using (var activity = source.StartActivity("place order"))
        {
            Assert.NotNull(activity);
            traceId = activity.TraceId;
            harness.Settings.Streams[FirstCatchupSubscription.Name] = await AppendAsync(3);
        }

        var subscription = new FirstCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.Settings.Received(FirstCatchupSubscription.Name).Count == 3);
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        AssertBatchesContinueTrace(stopped, FirstCatchupSubscription.Name, traceId, eventCount: 3);
    }

    [Fact]
    public async Task A_transaction_across_streams_is_traced_in_the_trace_it_was_appended_in()
    {
        var stopped = new ConcurrentQueue<Activity>();
        using var source = new ActivitySource($"test-{Guid.NewGuid():N}");
        using var listener = ListenToAppendsAndBatches(source, stopped);
        await using var harness = CreateHarness();
        var category = $"transfer{Guid.NewGuid():N}";
        harness.Settings.Filters[FilteredAllCatchupSubscription.Name] = StreamFilter.Prefix($"{category}-");
        ActivityTraceId traceId;
        using (var activity = source.StartActivity("transfer"))
        {
            Assert.NotNull(activity);
            traceId = activity.TraceId;
            await using var client = new KurrentDBClient(KurrentDBClientSettings.Create(fixture.ConnectionString));
            var records = Enumerable.Range(0, 4)
                .Select(i => new AppendRecord($"{category}-{i % 2}", new EventData(Uuid.NewUuid(), EventType, Encoding.UTF8.GetBytes($"event-{i}"))))
                .ToList();
            await client.AppendRecordsAsync(records, new List<ConsistencyCheck>(), cancellationToken: TestContext.Current.CancellationToken);
        }

        var subscription = new FilteredAllCatchupSubscription(harness.Services);
        await subscription.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => harness.Settings.Received(FilteredAllCatchupSubscription.Name).Count == 4);
        await subscription.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, harness.Settings.ReceivedStreams(FilteredAllCatchupSubscription.Name).Select(s => s.Value).Distinct().Count());
        AssertBatchesContinueTrace(stopped, FilteredAllCatchupSubscription.Name, traceId, eventCount: 4);
    }

    // The KurrentDB client only stores the trace with the events when its own source is listened to.
    private static ActivityListener ListenToAppendsAndBatches(ActivitySource source, ConcurrentQueue<Activity> stopped)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == source.Name || s.Name == "kurrentdb" || s.Name == KurrentDBCatchupSubscriptionTracing.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped.Enqueue
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    // Listeners see every activity in the process, including the batches of tests running at the same time.
    private static void AssertBatchesContinueTrace(IEnumerable<Activity> stopped, string subscriptionName, ActivityTraceId traceId, int eventCount)
    {
        var batches = stopped.Where(a => a.Source.Name == KurrentDBCatchupSubscriptionTracing.ActivitySourceName && a.Kind == ActivityKind.Consumer
            && Equals(a.GetTagItem("continuum.subscription.name"), subscriptionName)).ToList();
        Assert.NotEmpty(batches);
        Assert.All(batches, batch =>
        {
            Assert.Equal(traceId, batch.TraceId);
            Assert.Empty(batch.Links);
        });
        Assert.Equal(eventCount, batches.Sum(batch => (int)batch.GetTagItem("continuum.event.count")!));
    }

    private Harness CreateHarness(InMemoryCheckpointStore? checkpointStore = null, bool enabled = true,
        Action<KurrentDBCatchupSubscriptionOptions>? configure = null)
    {
        checkpointStore ??= new InMemoryCheckpointStore();
        var typeMapper = new TestTypeMapper();
        typeMapper.AddType(typeof(string), EventType);

        var logs = new CapturingLoggerProvider();
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(logs));
        services.AddSingleton(logs);
        services.AddSingleton(new TestSubscriptionSettings());
        services.AddSingleton(new KurrentDBSubscriptionContext(ConnectionName));
        services.AddSingleton<KurrentDBCatchupSubscriptionStatusRegistry>();
        services.AddSingleton(sp => new KurrentDBCatchupSubscriptionMetrics(sp.GetRequiredService<KurrentDBCatchupSubscriptionStatusRegistry>()));
        services.AddKeyedSingleton(ConnectionName, (_, _) => new KurrentDBClient(KurrentDBClientSettings.Create(fixture.ConnectionString)));
        foreach (var name in new[] { FirstCatchupSubscription.Name, SecondCatchupSubscription.Name, FilteredAllCatchupSubscription.Name })
        {
            services.AddOptions<KurrentDBCatchupSubscriptionOptions>(name).Configure(options =>
            {
                if (!enabled)
                {
                    options.Enabled = false;
                }
                options.CheckpointStore = checkpointStore;
                options.GrainStorageSerializer = new Utf8StringSerializer();
                options.TypeMapper = typeMapper;
                options.StreamNameParser = new DefaultKurrentDBStreamNameParser();
                configure?.Invoke(options);
            });
        }
        return new Harness(services.BuildServiceProvider(), checkpointStore);
    }

    private async Task<string> AppendAsync(int count, string? stream = null, int start = 0, ulong? expectedRevision = null, string eventType = EventType)
    {
        stream ??= $"test-{Guid.NewGuid():N}";
        await using var client = new KurrentDBClient(KurrentDBClientSettings.Create(fixture.ConnectionString));
        var events = Enumerable.Range(start, count)
            .Select(i => new EventData(Uuid.NewUuid(), eventType, Encoding.UTF8.GetBytes($"event-{i}")))
            .ToList();
        var state = expectedRevision is { } revision ? StreamState.StreamRevision(revision) : StreamState.NoStream;
        await client.AppendToStreamAsync(stream, state, events, cancellationToken: TestContext.Current.CancellationToken);
        return stream;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            await Task.Delay(50, timeout.Token);
        }
    }

    private sealed class Harness(ServiceProvider services, InMemoryCheckpointStore checkpointStore) : IAsyncDisposable
    {
        public IServiceProvider Services => services;
        public InMemoryCheckpointStore CheckpointStore => checkpointStore;
        public TestSubscriptionSettings Settings => services.GetRequiredService<TestSubscriptionSettings>();
        public KurrentDBCatchupSubscriptionStatusRegistry Registry => services.GetRequiredService<KurrentDBCatchupSubscriptionStatusRegistry>();
        public CapturingLoggerProvider Logs => services.GetRequiredService<CapturingLoggerProvider>();

        public KurrentDBCatchupSubscriptionState? State(string name) => Registry.TryGetStatus(name, ConnectionName, out var status) ? status!.State : null;

        public Task<HealthCheckResult> CheckHealthAsync()
        {
            var healthCheck = new KurrentDBCatchupSubscriptionsHealthCheck(Registry);
            var context = new HealthCheckContext { Registration = new HealthCheckRegistration("test", healthCheck, HealthStatus.Unhealthy, null) };
            return healthCheck.CheckHealthAsync(context);
        }

        public ValueTask DisposeAsync() => services.DisposeAsync();
    }

    public sealed class TestSubscriptionSettings
    {
        private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _received = new();
        private readonly ConcurrentDictionary<string, ConcurrentQueue<IStreamName>> _receivedStreams = new();

        public ConcurrentDictionary<string, string> Streams { get; } = new();
        public ConcurrentDictionary<string, IEventFilter> Filters { get; } = new();

        public List<IStreamName> ReceivedStreams(string subscriptionName) => _receivedStreams.GetOrAdd(subscriptionName, _ => new()).ToList();
        public ConcurrentBag<string> Failing { get; } = [];
        public ConcurrentDictionary<string, bool> TransientFailing { get; } = new();

        public List<string> Received(string subscriptionName) => _received.GetOrAdd(subscriptionName, _ => new()).ToList();

        public Task HandleAsync(string subscriptionName, IEnumerable<IStreamedEvent<object>> events)
        {
            if (Failing.Contains(subscriptionName))
            {
                throw new InvalidOperationException("The handler rejected the batch.");
            }
            if (TransientFailing.GetValueOrDefault(subscriptionName))
            {
                throw new TimeoutException("The handler timed out.");
            }
            Record(subscriptionName, events);
            return Task.CompletedTask;
        }

        public void Record(string subscriptionName, IEnumerable<IStreamedEvent<object>> events)
        {
            var received = _received.GetOrAdd(subscriptionName, _ => new());
            var receivedStreams = _receivedStreams.GetOrAdd(subscriptionName, _ => new());
            foreach (var streamedEvent in events)
            {
                received.Enqueue((string)streamedEvent.Event);
                receivedStreams.Enqueue(streamedEvent.StreamName);
            }
        }
    }

    public abstract class TestCatchupSubscription<TSelf>(IServiceProvider serviceProvider)
        : KurrentDBStreamCatchupSubscription<TSelf, KurrentDBCatchupSubscriptionOptions>(serviceProvider)
        where TSelf : TestCatchupSubscription<TSelf>
    {
        private readonly TestSubscriptionSettings _settings = serviceProvider.GetRequiredService<TestSubscriptionSettings>();

        public override string StreamName => _settings.Streams[Name];

        protected override Task OnNextBatchAsync(List<IStreamedEvent<object>> streamEvents) => _settings.HandleAsync(Name, streamEvents);
    }

    public sealed class FirstCatchupSubscription(IServiceProvider serviceProvider) : TestCatchupSubscription<FirstCatchupSubscription>(serviceProvider);

    public sealed class SecondCatchupSubscription(IServiceProvider serviceProvider) : TestCatchupSubscription<SecondCatchupSubscription>(serviceProvider);

    public sealed class FilteredAllCatchupSubscription(IServiceProvider serviceProvider)
        : KurrentDBAllStreamCatchupSubscription<FilteredAllCatchupSubscription, KurrentDBCatchupSubscriptionOptions>(serviceProvider)
    {
        private readonly TestSubscriptionSettings _settings = serviceProvider.GetRequiredService<TestSubscriptionSettings>();

        public override IEventFilter? Filter => _settings.Filters.TryGetValue(Name, out var filter) ? filter : base.Filter;

        protected override Task OnNextBatchAsync(List<IStreamedEvent<object>> streamEvents) => _settings.HandleAsync(Name, streamEvents);
    }

    public sealed class InMemoryCheckpointStore : ICheckpointStore<ulong>
    {
        public ConcurrentDictionary<CheckpointKey, ulong> Checkpoints { get; } = new();

        /// <summary>The checkpoints of the default connection by subscription name.</summary>
        public Dictionary<string, ulong> Positions => Checkpoints
            .Where(checkpoint => checkpoint.Key.SourceConnectionName == ConnectionName)
            .ToDictionary(checkpoint => checkpoint.Key.SubscriptionName, checkpoint => checkpoint.Value);

        public Task<ulong?> GetLastCheckpointAsync(CheckpointKey key, CancellationToken cancellationToken = default)
            => Task.FromResult(Checkpoints.TryGetValue(key, out var position) ? position : (ulong?)null);

        public Task StoreCheckpointAsync(CheckpointKey key, ulong streamPosition, CancellationToken cancellationToken = default)
        {
            Checkpoints[key] = streamPosition;
            return Task.CompletedTask;
        }
    }

    public sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => _messages.ToArray();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => messages.Enqueue(formatter(state, exception));
        }
    }

    internal sealed class TestTypeMapper : TypeMapper;

    internal sealed class Utf8StringSerializer : IGrainStorageSerializer
    {
        public BinaryData Serialize<T>(T? input) => throw new NotSupportedException();

        public T Deserialize<T>(BinaryData input) => (T)(object)input.ToString();
    }
}
