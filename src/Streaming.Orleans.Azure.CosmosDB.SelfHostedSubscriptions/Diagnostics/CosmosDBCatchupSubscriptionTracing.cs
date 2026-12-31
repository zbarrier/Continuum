namespace Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions.Diagnostics;

/// <summary>
///     Names the activity source catch-up subscriptions trace their batches with. Collect the traces with OpenTelemetry's
///     <c>AddSource</c>.
/// </summary>
/// <remarks>
///     Each delivery of a batch is one activity. The change feed processor redelivers a batch that failed, possibly to
///     another instance, so a retry is an activity of its own rather than a child of the one that failed. A batch whose
///     events all come from one append continues that append's trace; any other batch starts its own trace, linked to the
///     trace of each append it holds events of.
/// </remarks>
public static class CosmosDBCatchupSubscriptionTracing
{
    /// <summary>
    ///     The name of the <see cref="System.Diagnostics.ActivitySource" /> batches are traced with.
    /// </summary>
    public const string ActivitySourceName = CosmosDBCatchupSubscriptionMetrics.MeterName;
}
