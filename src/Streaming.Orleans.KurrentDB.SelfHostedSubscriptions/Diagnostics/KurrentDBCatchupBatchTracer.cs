using System.Diagnostics;

using Continuum.Streaming.Orleans.Diagnostics;

namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Diagnostics;

/// <summary>
///     Starts the activities of one subscription's batches, and of the attempts to handle them.
/// </summary>
internal sealed class KurrentDBCatchupBatchTracer(string subscriptionName, string connectionName, string streamName)
{
    internal const string StreamTag = "continuum.stream.name";
    internal const string AttemptCountTag = "continuum.batch.attempt.count";

    private static readonly ActivitySource ActivitySource = new(KurrentDBCatchupSubscriptionTracing.ActivitySourceName);

    private readonly SubscriptionBatchTracer _tracer = new(ActivitySource, "kurrentdb", subscriptionName, connectionName);

    /// <summary>
    ///     Starts the activity of a batch and makes it the current one, or returns <see langword="null" /> when nobody is
    ///     listening.
    /// </summary>
    public Activity? StartBatch(List<IStreamedEvent<object>> batch, KurrentDBBatchRetryState state)
    {
        // OpenTelemetry has no unsigned integers and would export these as text.
        var activity = _tracer.StartBatch(batch, (long)state.FirstPosition, (long)state.LastPosition);
        activity?.SetTag(StreamTag, streamName);
        return activity;
    }

    /// <summary>
    ///     Starts the activity of an attempt to handle the batch of <paramref name="batchActivity" />.
    /// </summary>
    public Activity? StartAttempt(Activity? batchActivity, int attempt)
    {
        if (batchActivity is null)
        {
            return null;
        }
        batchActivity.SetTag(AttemptCountTag, attempt);
        var activity = ActivitySource.StartActivity($"attempt {attempt}");
        activity?.SetTag(SubscriptionBatchTracer.SubscriptionTag, subscriptionName);
        activity?.SetTag(SubscriptionBatchTracer.AttemptTag, attempt);
        return activity;
    }

    /// <summary>
    ///     Marks an attempt as failed and records the exception on it.
    /// </summary>
    public static void FailAttempt(Activity? activity, Exception exception)
        => SubscriptionBatchTracer.Fail(activity, exception, recordException: true);

    /// <summary>
    ///     Marks a batch as failed. The exception itself is recorded on the attempt that threw it.
    /// </summary>
    public static void FailBatch(Activity? activity, Exception exception)
        => SubscriptionBatchTracer.Fail(activity, exception, recordException: false);
}
