using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;

using Continuum.Events;
using Continuum.Orleans.Events;
using Continuum.Streaming.Orleans.KurrentDB.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.Extensions;
using Continuum.Streaming.Orleans.KurrentDB.Monitors;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Diagnostics;

using Microsoft.Extensions.Logging.Abstractions;

using Polly;
using Polly.Retry;

namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Tests;

/// <summary>
/// Verifies the activities traced for each batch: which trace a batch belongs to, how it is linked to the traces its
/// events were appended in, and how failed attempts show up under it.
/// </summary>
public sealed class KurrentDBCatchupBatchTracingTests : IDisposable
{
    private const string TraceA = "0af7651916cd43dd8448eb211c80319c";
    private const string SpanA = "b7ad6b7169203331";
    private const string TraceB = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string SpanB = "00f067aa0ba902b7";

    private sealed record OrderPlaced(int Number);

    private sealed class NullCheckpointStore : ICheckpointStore<ulong>
    {
        public Task<ulong?> GetLastCheckpointAsync(CheckpointKey key, CancellationToken cancellationToken = default) => Task.FromResult<ulong?>(null);

        public Task StoreCheckpointAsync(CheckpointKey key, ulong streamPosition, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    // Listeners see every activity in the process, so a name of its own keeps each test to its own activities.
    private readonly string _subscriptionName = $"orders-{Guid.NewGuid():N}";
    private readonly ConcurrentQueue<Activity> _stopped = new();
    private readonly ActivityListener _listener;

    public KurrentDBCatchupBatchTracingTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == KurrentDBCatchupSubscriptionTracing.ActivitySourceName,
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

    private Activity Batch => Assert.Single(_stopped, a => a.Kind == ActivityKind.Consumer);

    private List<Activity> Attempts => [.. _stopped.Where(a => a.Kind == ActivityKind.Internal)];

    private static StreamedEvent<object> Event(ulong position, string? traceId = null, string? spanId = null)
    {
        var name = new DefaultKurrentDBStreamNameParser().Parse("order-1");
        return new StreamedEvent<object>(Guid.NewGuid(), nameof(OrderPlaced), name, 0,
            KurrentDBStreamedEventConversions.ToCursor("store", name, position), DateTime.UtcNow, new OrderPlaced((int)position),
            EventMetadata.Create(null, traceId, spanId, null));
    }

    private static ResiliencePipeline Retry(int maxRetryAttempts) => new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle<TimeoutException>(),
            MaxRetryAttempts = maxRetryAttempts,
            Delay = TimeSpan.Zero
        })
        .Build();

    private async Task RunAsync(StreamedEvent<object>[] events, Func<Task>? handler = null, ResiliencePipeline? pipeline = null,
        CancellationToken? cancellationToken = null)
    {
        var channel = Channel.CreateUnbounded<StreamedEvent<object>>();
        foreach (var streamedEvent in events)
        {
            Assert.True(channel.Writer.TryWrite(streamedEvent));
        }
        channel.Writer.Complete();
        var monitor = new KurrentDBCheckpointMonitor(NullLogger.Instance, new KurrentDBCheckpointMonitorOptions(), new NullCheckpointStore(),
            "store", _subscriptionName, KurrentDBStreams.All);
        var receiver = new KurrentDBCatchupBatchReceiver(channel.Reader, monitor, _ => handler?.Invoke() ?? Task.CompletedTask, 100, pipeline,
            tracer: new KurrentDBCatchupBatchTracer(_subscriptionName, "store", KurrentDBStreams.All));
        await receiver.RunAsync(cancellationToken ?? TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_batch_of_one_append_continues_its_trace()
    {
        Activity? current = null;
        await RunAsync([Event(10, TraceA, SpanA), Event(20, TraceA, SpanA)], () =>
        {
            current = Activity.Current;
            return Task.CompletedTask;
        });

        Assert.Equal(TraceA, Batch.TraceId.ToHexString());
        Assert.Equal(SpanA, Batch.ParentSpanId.ToHexString());
        Assert.True(Batch.HasRemoteParent);
        Assert.Empty(Batch.Links);

        // Work done by the handler is traced under the attempt.
        var attempt = Assert.Single(Attempts);
        Assert.Same(attempt, current);
        Assert.Equal(Batch.SpanId, attempt.ParentSpanId);
        Assert.Equal(TraceA, attempt.TraceId.ToHexString());
    }

    [Fact]
    public async Task A_batch_of_several_appends_starts_a_trace_linked_to_each()
    {
        await RunAsync([Event(10, TraceA, SpanA), Event(20, TraceB, SpanB), Event(30, TraceA, SpanA)]);

        Assert.Equal(default, Batch.ParentSpanId);
        Assert.DoesNotContain(Batch.TraceId.ToHexString(), new[] { TraceA, TraceB });
        Assert.Equal([(TraceA, SpanA), (TraceB, SpanB)], Batch.Links.Select(l => (l.Context.TraceId.ToHexString(), l.Context.SpanId.ToHexString())));
    }

    [Fact]
    public async Task A_batch_mixing_traced_and_untraced_events_starts_a_linked_trace()
    {
        await RunAsync([Event(10, TraceA, SpanA), Event(20)]);

        Assert.Equal(default, Batch.ParentSpanId);
        Assert.NotEqual(TraceA, Batch.TraceId.ToHexString());
        Assert.Equal(TraceA, Assert.Single(Batch.Links).Context.TraceId.ToHexString());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("not-a-trace", SpanA)]
    [InlineData(TraceA, "")]
    [InlineData("00000000000000000000000000000000", SpanA)]
    public async Task Events_without_a_usable_trace_start_an_unlinked_trace(string? traceId, string? spanId)
    {
        await RunAsync([Event(10, traceId, spanId)]);

        Assert.Equal(default, Batch.ParentSpanId);
        Assert.NotEqual(default, Batch.TraceId);
        Assert.Empty(Batch.Links);
    }

    [Fact]
    public async Task A_new_trace_does_not_continue_the_ambient_activity()
    {
        using var ambient = new Activity("ambient").Start();

        await RunAsync([Event(10)]);

        Assert.NotEqual(ambient.TraceId, Batch.TraceId);
        Assert.Equal(default, Batch.ParentSpanId);
        Assert.Same(ambient, Activity.Current);
    }

    [Fact]
    public async Task Failed_attempts_are_traced_under_the_batch_that_eventually_succeeds()
    {
        var calls = 0;
        await RunAsync([Event(10, TraceA, SpanA), Event(20, TraceB, SpanB)],
            () => ++calls < 3 ? throw new TimeoutException("Not yet.") : Task.CompletedTask, Retry(5));

        Assert.Equal(["attempt 1", "attempt 2", "attempt 3"], Attempts.Select(a => a.DisplayName));
        Assert.All(Attempts, a => Assert.Equal(Batch.SpanId, a.ParentSpanId));
        Assert.All(Attempts.Take(2), a =>
        {
            Assert.Equal(ActivityStatusCode.Error, a.Status);
            Assert.Equal("Not yet.", a.StatusDescription);
            Assert.Equal(typeof(TimeoutException).FullName, a.GetTagItem("error.type"));
            Assert.Equal("exception", Assert.Single(a.Events).Name);
        });
        Assert.Equal(ActivityStatusCode.Unset, Attempts[2].Status);
        Assert.Equal(ActivityStatusCode.Unset, Batch.Status);
        Assert.Equal(3, Batch.GetTagItem("continuum.batch.attempt.count"));
    }

    [Fact]
    public async Task A_batch_that_is_given_up_on_is_an_error()
    {
        await Assert.ThrowsAsync<KurrentDBBatchProcessingException>(() =>
            RunAsync([Event(10)], () => throw new InvalidOperationException("Rejected."), Retry(5)));

        Assert.Equal(ActivityStatusCode.Error, Assert.Single(Attempts).Status);
        Assert.Equal(ActivityStatusCode.Error, Batch.Status);
        Assert.Equal(typeof(InvalidOperationException).FullName, Batch.GetTagItem("error.type"));
        Assert.Empty(Batch.Events);
    }

    [Fact]
    public async Task Stopping_the_subscription_is_not_an_error()
    {
        using var stopping = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync([Event(10)], () =>
        {
            stopping.Cancel();
            throw new OperationCanceledException(stopping.Token);
        }, cancellationToken: stopping.Token));

        Assert.Equal(ActivityStatusCode.Unset, Assert.Single(Attempts).Status);
        Assert.Equal(ActivityStatusCode.Unset, Batch.Status);
    }

    [Fact]
    public async Task A_batch_is_tagged_with_what_it_holds()
    {
        await RunAsync([Event(10), Event(20)]);

        Assert.Equal($"{_subscriptionName} batch", Batch.DisplayName);
        Assert.Equal("kurrentdb", Batch.GetTagItem("db.system.name"));
        Assert.Equal("store", Batch.GetTagItem("continuum.connection.name"));
        Assert.Equal(KurrentDBStreams.All, Batch.GetTagItem("continuum.stream.name"));
        Assert.Equal(2, Batch.GetTagItem("continuum.event.count"));
        Assert.Equal(10L, Batch.GetTagItem("continuum.batch.first_position"));
        Assert.Equal(20L, Batch.GetTagItem("continuum.batch.last_position"));
        Assert.Equal(1, Batch.GetTagItem("continuum.batch.attempt.count"));
    }
}
