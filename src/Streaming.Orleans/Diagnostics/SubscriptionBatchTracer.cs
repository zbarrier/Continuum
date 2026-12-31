using System.Diagnostics;

namespace Continuum.Streaming.Orleans.Diagnostics;

/// <summary>
///     Starts the activities self-hosted subscriptions trace their batches with, so every provider names, tags and links
///     them the same way.
/// </summary>
/// <remarks>
///     A batch whose events all come from one append continues that append's trace. Any other batch starts its own trace,
///     linked to the trace of each append it holds events of.
/// </remarks>
internal sealed class SubscriptionBatchTracer(ActivitySource activitySource, string dbSystem, string subscriptionName, string connectionName)
{
    internal const string DbSystemTag = "db.system.name";
    internal const string SubscriptionTag = "continuum.subscription.name";
    internal const string ConnectionTag = "continuum.connection.name";
    internal const string EventCountTag = "continuum.event.count";
    internal const string FirstPositionTag = "continuum.batch.first_position";
    internal const string LastPositionTag = "continuum.batch.last_position";
    internal const string AttemptTag = "continuum.batch.attempt";
    internal const string ErrorTypeTag = "error.type";

    /// <summary>
    ///     Starts the activity of a batch and makes it the current one, or returns <see langword="null" /> when nobody is
    ///     listening.
    /// </summary>
    /// <param name="batch">The events of the batch.</param>
    /// <param name="firstPosition">The position of the first event.</param>
    /// <param name="lastPosition">The position of the last event.</param>
    public Activity? StartBatch(List<IStreamedEvent<object>> batch, long firstPosition, long lastPosition)
    {
        if (!activitySource.HasListeners())
        {
            return null;
        }

        var name = $"{subscriptionName} batch";
        var (contexts, isSingleAppend) = GetAppendContexts(batch);
        Activity? activity;
        if (isSingleAppend)
        {
            activity = activitySource.StartActivity(name, ActivityKind.Consumer, contexts[0]);
        }
        else
        {
            // Without a parent, StartActivity falls back to the current activity, which has nothing to do with the batch.
            var previous = Activity.Current;
            Activity.Current = null;
            activity = activitySource.StartActivity(name, ActivityKind.Consumer, parentContext: default,
                links: contexts.Select(context => new ActivityLink(context)));
            if (activity is null)
            {
                Activity.Current = previous;
            }
        }

        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag(DbSystemTag, dbSystem);
            activity.SetTag(SubscriptionTag, subscriptionName);
            activity.SetTag(ConnectionTag, connectionName);
            activity.SetTag(EventCountTag, batch.Count);
            activity.SetTag(FirstPositionTag, firstPosition);
            activity.SetTag(LastPositionTag, lastPosition);
        }
        return activity;
    }

    /// <summary>
    ///     Marks an activity as failed.
    /// </summary>
    /// <param name="activity">The activity, or <see langword="null" /> when nobody is listening.</param>
    /// <param name="exception">The exception that failed it.</param>
    /// <param name="recordException">
    ///     Whether to record the exception itself, which is done once, on the activity of the work that threw it.
    /// </param>
    public static void Fail(Activity? activity, Exception exception, bool recordException)
    {
        if (activity is null)
        {
            return;
        }
        activity.SetStatus(ActivityStatusCode.Error, exception.Message);
        activity.SetTag(ErrorTypeTag, exception.GetType().FullName);
        if (recordException)
        {
            activity.AddException(exception);
        }
    }

    /// <summary>
    ///     Gets the distinct trace contexts the batch's events were appended in, and whether they were all appended in
    ///     the same one.
    /// </summary>
    private static (List<ActivityContext> Contexts, bool IsSingleAppend) GetAppendContexts(List<IStreamedEvent<object>> batch)
    {
        var contexts = new List<ActivityContext>();
        var seen = new HashSet<(string TraceId, string SpanId)>();
        var isAnyUntraced = false;
        foreach (var streamedEvent in batch)
        {
            if (streamedEvent.Metadata is not { TraceId: { } traceId, SpanId: { } spanId })
            {
                isAnyUntraced = true;
                continue;
            }
            if (!seen.Add((traceId, spanId)))
            {
                continue;
            }
            // The stored context doesn't say whether the trace was sampled, so it is treated as sampled, as the
            // KurrentDB stream provider does.
            if (ActivityContext.TryParse($"00-{traceId}-{spanId}-01", null, isRemote: true, out var context))
            {
                contexts.Add(context);
            }
            else
            {
                isAnyUntraced = true;
            }
        }
        return (contexts, contexts.Count == 1 && !isAnyUntraced);
    }
}
