using System.Collections.Concurrent;
using System.Diagnostics;

using Continuum.Orleans.Events;
using Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions.Diagnostics;

namespace Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions.Tests;

/// <summary>
/// Verifies the activity traced for each delivery of a batch: which trace it belongs to, how it is linked to the traces
/// its events were appended in, and how redeliveries are numbered.
/// </summary>
public sealed class CosmosDBCatchupBatchTracingTests : IDisposable
{
    private const string TraceA = "0af7651916cd43dd8448eb211c80319c";
    private const string SpanA = "b7ad6b7169203331";
    private const string TraceB = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string SpanB = "00f067aa0ba902b7";

    // Listeners see every activity in the process, so a name of its own keeps each test to its own activities.
    private readonly string _subscriptionName = $"orders-{Guid.NewGuid():N}";
    private readonly ConcurrentQueue<Activity> _stopped = new();
    private readonly ActivityListener _listener;
    private readonly CosmosDBCatchupBatchTracer _tracer;

    public CosmosDBCatchupBatchTracingTests()
    {
        _tracer = new CosmosDBCatchupBatchTracer(_subscriptionName, "store", "events");
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == CosmosDBCatchupSubscriptionTracing.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (Equals(activity.GetTagItem("continuum.subscription.name"), _subscriptionName))
                {
                    _stopped.Enqueue(activity);
                }
            }
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose() => _listener.Dispose();

    private Activity Batch => Assert.Single(_stopped);

    private IEnumerable<object?> Attempts => _stopped.Select(a => a.GetTagItem("continuum.batch.attempt"));

    private static StreamedEvent<object> Event(long lsn, string? traceId = null, string? spanId = null)
        => new(Guid.NewGuid(), "order-placed", new DefaultCosmosDBStreamNameParser().Parse("order/1"), 1,
            new StreamedEventCursor("store", "events", "0", lsn, 0), DateTime.UtcNow, "event", EventMetadata.Create(null, traceId, spanId, null));

    private Task RunAsync(IStreamedEvent<object>[] events, Func<Task>? handler = null, string leaseToken = "0", CancellationTokenSource? stopping = null)
        => _tracer.HandleAsync(leaseToken, [.. events], handler ?? (() => Task.CompletedTask), stopping?.Token ?? TestContext.Current.CancellationToken);

    private Task FailAsync(IStreamedEvent<object>[] events, string leaseToken = "0")
        => Assert.ThrowsAsync<TimeoutException>(() => RunAsync(events, () => throw new TimeoutException("Not yet."), leaseToken));

    [Fact]
    public async Task A_batch_of_one_append_continues_its_trace()
    {
        Activity? current = null;
        await RunAsync([Event(10, TraceA, SpanA), Event(10, TraceA, SpanA)], () =>
        {
            current = Activity.Current;
            return Task.CompletedTask;
        });

        Assert.Equal(TraceA, Batch.TraceId.ToHexString());
        Assert.Equal(SpanA, Batch.ParentSpanId.ToHexString());
        Assert.True(Batch.HasRemoteParent);
        Assert.Empty(Batch.Links);
        Assert.Same(Batch, current);
    }

    [Fact]
    public async Task A_batch_of_several_appends_starts_a_trace_linked_to_each()
    {
        using var ambient = new Activity("ambient").Start();

        await RunAsync([Event(10, TraceA, SpanA), Event(11, TraceB, SpanB), Event(12)]);

        Assert.Equal(default, Batch.ParentSpanId);
        Assert.DoesNotContain(Batch.TraceId.ToHexString(), new[] { TraceA, TraceB, ambient.TraceId.ToHexString() });
        Assert.Equal([(TraceA, SpanA), (TraceB, SpanB)], Batch.Links.Select(l => (l.Context.TraceId.ToHexString(), l.Context.SpanId.ToHexString())));
        Assert.Same(ambient, Activity.Current);
    }

    [Fact]
    public async Task A_batch_is_tagged_with_what_it_holds()
    {
        await RunAsync([Event(10), Event(20)], leaseToken: "3");

        Assert.Equal($"{_subscriptionName} batch", Batch.DisplayName);
        Assert.Equal(ActivityKind.Consumer, Batch.Kind);
        Assert.Equal("azure.cosmosdb", Batch.GetTagItem("db.system.name"));
        Assert.Equal("events", Batch.GetTagItem("db.collection.name"));
        Assert.Equal("store", Batch.GetTagItem("continuum.connection.name"));
        Assert.Equal("3", Batch.GetTagItem("continuum.lease.token"));
        Assert.Equal(2, Batch.GetTagItem("continuum.event.count"));
        Assert.Equal(10L, Batch.GetTagItem("continuum.batch.first_position"));
        Assert.Equal(20L, Batch.GetTagItem("continuum.batch.last_position"));
        Assert.Equal(1, Batch.GetTagItem("continuum.batch.attempt"));
    }

    [Fact]
    public async Task A_batch_without_events_is_handled_but_not_traced()
    {
        var handled = false;
        await RunAsync([], () =>
        {
            handled = true;
            return Task.CompletedTask;
        });

        Assert.True(handled);
        Assert.Empty(_stopped);
    }

    [Fact]
    public async Task Each_redelivery_of_a_failed_batch_is_traced_with_its_attempt()
    {
        await FailAsync([Event(10, TraceA, SpanA)]);
        await FailAsync([Event(10, TraceA, SpanA)]);
        // A redelivery can hold more events than the delivery that failed.
        await RunAsync([Event(10, TraceA, SpanA), Event(11, TraceB, SpanB)]);
        await RunAsync([Event(12)]);

        Assert.Equal([1, 2, 3, 1], Attempts);
        Assert.All(_stopped.Take(2), a =>
        {
            Assert.Equal(TraceA, a.TraceId.ToHexString());
            Assert.Equal(ActivityStatusCode.Error, a.Status);
            Assert.Equal("Not yet.", a.StatusDescription);
            Assert.Equal(typeof(TimeoutException).FullName, a.GetTagItem("error.type"));
            Assert.Equal("exception", Assert.Single(a.Events).Name);
        });
        Assert.All(_stopped.Skip(2), a => Assert.Equal(ActivityStatusCode.Unset, a.Status));
    }

    [Fact]
    public async Task Attempts_are_counted_per_lease_and_start_again_at_another_position()
    {
        await FailAsync([Event(10)], "0");
        await RunAsync([Event(10)], leaseToken: "1");
        // Another instance handled the failed batch before the lease came back.
        await FailAsync([Event(20)], "0");
        await RunAsync([Event(20)], leaseToken: "0");

        Assert.Equal([1, 1, 1, 2], Attempts);
    }

    [Fact]
    public async Task Stopping_the_subscription_is_not_an_error()
    {
        using var stopping = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync([Event(10)], () =>
        {
            stopping.Cancel();
            throw new OperationCanceledException(stopping.Token);
        }, stopping: stopping));
        await RunAsync([Event(10)]);

        Assert.All(_stopped, a => Assert.Equal(ActivityStatusCode.Unset, a.Status));
        Assert.Equal([1, 1], Attempts);
    }
}
