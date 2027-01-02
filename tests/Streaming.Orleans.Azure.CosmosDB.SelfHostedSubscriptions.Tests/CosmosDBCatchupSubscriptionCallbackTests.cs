using System.Diagnostics.Metrics;
using System.Text;
using System.Text.Json;

using Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions.Configuration;
using Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions.Diagnostics;
using Continuum.Streams;
using Continuum.TypeMapping;

using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;

using Orleans.Storage;

namespace Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions.Tests;

/// <summary>
/// Drives the change feed processor callbacks directly to verify that only events handed to the handler are counted
/// and that the subscription stays retrying while any lease is still failing.
/// </summary>
public class CosmosDBCatchupSubscriptionCallbackTests
{
    private const string ConnectionName = "cosmosdb";
    private const string EventType = "test-event";
    private const string TraceId = "0af7651916cd43dd8448eb211c80319c";
    private const string SpanId = "b7ad6b7169203331";

    [Fact]
    public async Task Counts_only_the_events_handed_to_the_handler()
    {
        using var harness = new Harness(UnknownEventTypeBehavior.Skip);
        long eventsProcessed = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == CosmosDBCatchupSubscriptionMetrics.MeterName && instrument.Name == "continuum.subscription.events.processed")
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref eventsProcessed, value));
        listener.Start();

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("0"), Changes(
            Event(1, "event-0"),
            Item("hdr", 1, EventType, "\"header\""),
            Item("evt", 2, "unknown-type", "\"unknown\""),
            Item("hdr", 3, EventType, "\"deleted\"", deleted: true),
            Event(4, "event-1")), CancellationToken.None);

        Assert.Equal(["event-0", "event-1"], harness.Subscription.Received);
        Assert.Equal(2, Interlocked.Read(ref eventsProcessed));
    }

    [Fact]
    public async Task Halts_the_batch_on_an_unknown_event_type_by_default()
    {
        using var harness = new Harness();

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Subscription.HandleChangeStreamAsync(new LeaseContext("0"), Changes(
            Event(1, "event-0"),
            Item("evt", 2, "unknown-type", "\"unknown\""),
            Event(3, "event-1")), CancellationToken.None));

        Assert.Empty(harness.Subscription.Received);
    }

    [Fact]
    public async Task Stays_retrying_while_another_lease_is_still_failing()
    {
        using var harness = new Harness();

        await harness.Subscription.HandleErrorAsync("0", UserException("0"));
        await harness.Subscription.HandleErrorAsync("1", UserException("1"));
        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("0"), Changes(Event(1, "event-0")), CancellationToken.None);

        Assert.Equal(CosmosDBCatchupSubscriptionState.Retrying, harness.State);

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("1"), Changes(Event(1, "event-1")), CancellationToken.None);

        Assert.Equal(CosmosDBCatchupSubscriptionState.Running, harness.State);
    }

    [Fact]
    public async Task A_lease_that_never_failed_does_not_clear_another_lease_retry()
    {
        using var harness = new Harness();

        await harness.Subscription.HandleErrorAsync("0", UserException("0"));
        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("1"), Changes(Event(1, "event-0")), CancellationToken.None);

        Assert.Equal(CosmosDBCatchupSubscriptionState.Retrying, harness.State);
    }

    [Fact]
    public async Task An_infrastructure_error_reports_retrying_until_a_batch_succeeds()
    {
        using var harness = new Harness();
        var error = new InvalidOperationException("The lease was lost.");

        await harness.Subscription.HandleErrorAsync("0", error);

        Assert.Equal(CosmosDBCatchupSubscriptionState.Retrying, harness.State);
        Assert.Same(error, harness.Exception);

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("1"), Changes(Event(1, "event-0")), CancellationToken.None);

        Assert.Equal(CosmosDBCatchupSubscriptionState.Running, harness.State);
    }

    [Fact]
    public async Task An_infrastructure_error_recovery_does_not_clear_a_failing_lease()
    {
        using var harness = new Harness();

        await harness.Subscription.HandleErrorAsync("0", UserException("0"));
        await harness.Subscription.HandleErrorAsync("1", new InvalidOperationException("The lease was lost."));
        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("2"), Changes(Event(1, "event-0")), CancellationToken.None);

        Assert.Equal(CosmosDBCatchupSubscriptionState.Retrying, harness.State);
    }

    [Fact]
    public async Task Maps_item_metadata_onto_the_streamed_event()
    {
        using var harness = new Harness();
        var withMetadata = Event(1, "event-0").TrimEnd('}') + ""","meta":{"tenant":"t1"}}""";

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("0"), Changes(withMetadata, Event(2, "event-1")), CancellationToken.None);

        Assert.Equal("t1", harness.Subscription.ReceivedEvents[0].Metadata["tenant"]);
        Assert.Empty(harness.Subscription.ReceivedEvents[1].Metadata);
    }

    [Fact]
    public async Task Skips_snapshot_items()
    {
        using var harness = new Harness();

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("0"), Changes(
            Item("ss", 1, EventType, "\"snapshot\""),
            Event(2, "event-0")), CancellationToken.None);

        Assert.Equal(["event-0"], harness.Subscription.Received);
    }

    [Theory]
    [InlineData("not-a-guid", "test/stream")]
    [InlineData(null, "orders/")]
    public async Task Skips_a_malformed_change_and_delivers_the_rest_of_the_batch(string? id, string streamName)
    {
        using var harness = new Harness();

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("0"), Changes(
            Event(1, "event-0"),
            Item("evt", 2, EventType, "\"malformed\"", id: id, streamName: streamName),
            Event(3, "event-1")), CancellationToken.None);

        Assert.Equal(["event-0", "event-1"], harness.Subscription.Received);
    }

    [Fact]
    public async Task Maps_the_change_onto_the_streamed_event()
    {
        using var harness = new Harness();
        var id = Guid.NewGuid();
        var item = $$"""{"id":"{{id}}","type":"evt","streamName":"test/stream","ver":7,"dataType":"{{EventType}}","data":"event-0","subSeq":2,"_ts":1700000000,"_lsn":42}""";

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("3"), Changes(item), CancellationToken.None);

        var streamEvent = Assert.Single(harness.Subscription.ReceivedEvents);
        Assert.Equal(id, streamEvent.EventId);
        Assert.Equal(EventType, streamEvent.EventType);
        Assert.Equal("test/stream", streamEvent.StreamName.ToString());
        Assert.Equal(7UL, streamEvent.StreamVersion);
        Assert.Equal(new StreamedEventCursor(ConnectionName, "events", "3", 42, 2), streamEvent.Cursor);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000).UtcDateTime, streamEvent.Timestamp);
        Assert.Equal(DateTimeKind.Utc, streamEvent.Timestamp.Kind);
        Assert.Equal("event-0", streamEvent.Event);
    }

    [Fact]
    public async Task Delivers_the_events_of_a_transaction_in_the_order_they_were_appended()
    {
        using var harness = new Harness();

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("0"), Changes(
            Appended(5, 2, "a-2"), Item("hdr", 5, EventType, "\"header\""), Appended(5, 0, "a-0"), Appended(5, 1, "a-1"),
            Appended(6, 1, "b-1"), Appended(6, 0, "b-0"),
            Appended(9, 0, "c-0")), CancellationToken.None);

        Assert.Equal(["a-0", "a-1", "a-2", "b-0", "b-1", "c-0"], harness.Subscription.Received);
    }

    [Fact]
    public async Task Maps_the_append_onto_the_event_metadata()
    {
        using var harness = new Harness();
        var transactionId = Guid.NewGuid();

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("0"), Changes(
            Appended(5, 1, "event-1", $$"""
                "txId":"{{transactionId}}","txSize":3,"traceId":"{{TraceId}}","spanId":"{{SpanId}}","correlationId":"process-1","causationId":"event-1","streamTargets":["order/1"],"eventScopedStreamTargets":["order/2"]
                """)), CancellationToken.None);

        var metadata = Assert.Single(harness.Subscription.ReceivedEvents).Metadata;
        Assert.Equal(transactionId, metadata.TransactionId);
        Assert.Equal(3, metadata.TransactionSize);
        Assert.Equal(3, metadata.TransactionPartitionSize);
        Assert.Equal(1, metadata.TransactionPartitionIndex);
        Assert.Equal(TraceId, metadata.TraceId);
        Assert.Equal(SpanId, metadata.SpanId);
        Assert.Equal("process-1", metadata.CorrelationId);
        Assert.Equal("event-1", metadata.CausationId);
        Assert.Equal(["order/1"], metadata.StreamTargets);
        Assert.Equal(["order/2"], metadata.EventScopedStreamTargets);
    }

    [Theory]
    [InlineData("""
        "txId":"6f9619ff-8b86-d011-b42d-00cf4fc964ff"
        """)]
    [InlineData("""
        "txId":"6f9619ff-8b86-d011-b42d-00cf4fc964ff","txSize":1
        """)]
    public async Task Delivers_an_event_whose_transaction_is_incomplete_without_one(string transaction)
    {
        using var harness = new Harness();

        await harness.Subscription.HandleChangeStreamAsync(new LeaseContext("0"), Changes(Appended(5, 1, "event-1", transaction)), CancellationToken.None);

        Assert.Null(Assert.Single(harness.Subscription.ReceivedEvents).Metadata.TransactionId);
    }
    private static ChangeFeedProcessorUserException UserException(string leaseToken)
        => new(new InvalidOperationException("The handler rejected the batch."), new LeaseContext(leaseToken));

    private static string Event(int version, string data) => Item("evt", version, EventType, $"\"{data}\"");

    private static string Item(string type, int version, string dataType, string data, bool deleted = false, string? id = null, string streamName = "test/stream")
        => $$"""{"id":"{{id ?? Guid.NewGuid().ToString()}}","type":"{{type}}","streamName":"{{streamName}}","ver":{{version}},"dataType":"{{dataType}}","data":{{data}},"del":{{(deleted ? "true" : "false")}},"subSeq":0,"_ts":0,"_lsn":{{version}}}""";

    private static string Appended(long lsn, int subSequence, string data, string? extra = null)
        => $$"""{"id":"{{Guid.NewGuid()}}","type":"evt","streamName":"test/stream","ver":1,"dataType":"{{EventType}}","data":"{{data}}","subSeq":{{subSequence}},"_ts":0,"_lsn":{{lsn}}{{(extra is null ? "" : "," + extra)}}}""";

    private static MemoryStream Changes(params string[] items)
        => new(Encoding.UTF8.GetBytes($$"""{"Documents":[{{string.Join(",", items)}}]}"""));

    private sealed class Harness : IDisposable
    {
        private readonly ServiceProvider _services;

        public Harness(UnknownEventTypeBehavior unknownEventTypeBehavior = UnknownEventTypeBehavior.Halt)
        {
            var typeMapper = new TestTypeMapper();
            typeMapper.AddType(typeof(string), EventType);

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<CosmosDBCatchupSubscriptionStatusRegistry>();
            services.AddSingleton(sp => new CosmosDBCatchupSubscriptionMetrics(sp.GetRequiredService<CosmosDBCatchupSubscriptionStatusRegistry>()));
            services.AddKeyedSingleton(ConnectionName, (_, _) => new CosmosClient("AccountEndpoint=https://localhost:8081/;AccountKey=C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw=="));
            services.AddOptions<CosmosDBCatchupSubscriptionOptions>(LeaseCatchupSubscription.Name).Configure(options =>
            {
                options.ConnectionName = ConnectionName;
                options.DatabaseName = "database";
                options.MonitoredContainerName = "events";
                options.LeaseContainerName = "leases";
                options.InstanceName = "test-instance";
                options.GrainStorageSerializer = new JsonStringSerializer();
                options.TypeMapper = typeMapper;
                options.StreamNameParser = new DefaultCosmosDBStreamNameParser();
                options.UnknownEventTypeBehavior = unknownEventTypeBehavior;
            });
            _services = services.BuildServiceProvider();
            Subscription = new LeaseCatchupSubscription(_services);
        }

        public LeaseCatchupSubscription Subscription { get; }

        public CosmosDBCatchupSubscriptionState? State
            => _services.GetRequiredService<CosmosDBCatchupSubscriptionStatusRegistry>().TryGetStatus(LeaseCatchupSubscription.Name, out var status) ? status!.State : null;

        public Exception? Exception
            => _services.GetRequiredService<CosmosDBCatchupSubscriptionStatusRegistry>().TryGetStatus(LeaseCatchupSubscription.Name, out var status) ? status!.Exception : null;

        public void Dispose() => _services.Dispose();
    }

    private sealed class LeaseCatchupSubscription(IServiceProvider serviceProvider)
        : CosmosDBCatchupSubscription<LeaseCatchupSubscription, CosmosDBCatchupSubscriptionOptions>(serviceProvider)
    {
        public List<string> Received { get; } = [];

        public List<IStreamedEvent<object>> ReceivedEvents { get; } = [];

        protected override Task HandleStreamEventsAsync(ChangeFeedProcessorContext context, List<IStreamedEvent<object>> streamEvents, CancellationToken cancellationToken)
        {
            ReceivedEvents.AddRange(streamEvents);
            Received.AddRange(streamEvents.Select(streamEvent => (string)streamEvent.Event));
            return Task.CompletedTask;
        }
    }

    private sealed class LeaseContext(string leaseToken) : ChangeFeedProcessorContext
    {
        public override string LeaseToken => leaseToken;
        public override CosmosDiagnostics Diagnostics => null!;
        public override Headers Headers { get; } = new();
        public override FeedRange FeedRange => null!;
    }

    private sealed class TestTypeMapper : TypeMapper;

    private sealed class JsonStringSerializer : IGrainStorageSerializer
    {
        public BinaryData Serialize<T>(T? input) => throw new NotSupportedException();

        public T Deserialize<T>(BinaryData input) => (T)(object)JsonSerializer.Deserialize<string>(input.ToString())!;
    }
}
