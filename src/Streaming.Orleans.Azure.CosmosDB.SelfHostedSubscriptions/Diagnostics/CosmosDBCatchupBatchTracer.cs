using System.Collections.Concurrent;
using System.Diagnostics;

using Continuum.Streaming.Orleans.Diagnostics;

namespace Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions.Diagnostics;

/// <summary>
///     Traces the handling of one subscription's batches.
/// </summary>
internal sealed class CosmosDBCatchupBatchTracer(string subscriptionName, string connectionName, string containerName)
{
    internal const string ContainerTag = "db.collection.name";
    internal const string LeaseTag = "continuum.lease.token";

    private static readonly ActivitySource ActivitySource = new(CosmosDBCatchupSubscriptionTracing.ActivitySourceName);

    private readonly SubscriptionBatchTracer _tracer = new(ActivitySource, "azure.cosmosdb", subscriptionName, connectionName);

    // The batch each lease last failed on, identified by its first position. Another instance may handle the batch in
    // the meantime, so a lease that comes back at a different position starts counting again.
    private readonly ConcurrentDictionary<string, (long FirstPosition, int FailedAttempts)> _failures = new();

    /// <summary>
    ///     Runs <paramref name="handler" /> in the activity of the batch. A batch without events is not traced.
    /// </summary>
    public async Task HandleAsync(string leaseToken, List<IStreamedEvent<object>> batch, Func<Task> handler, CancellationToken cancellationToken)
    {
        if (batch.Count == 0)
        {
            await handler().ConfigureAwait(false);
            return;
        }

        var firstPosition = (long)batch[0].Cursor.SequenceNumber;
        var failedAttempts = _failures.TryGetValue(leaseToken, out var failure) && failure.FirstPosition == firstPosition
            ? failure.FailedAttempts
            : 0;

        using var activity = _tracer.StartBatch(batch, firstPosition, (long)batch[^1].Cursor.SequenceNumber);
        activity?.SetTag(ContainerTag, containerName);
        activity?.SetTag(LeaseTag, leaseToken);
        activity?.SetTag(SubscriptionBatchTracer.AttemptTag, failedAttempts + 1);
        try
        {
            await handler().ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _failures[leaseToken] = (firstPosition, failedAttempts + 1);
            SubscriptionBatchTracer.Fail(activity, ex, recordException: true);
            throw;
        }
        _failures.TryRemove(leaseToken, out _);
    }
}
