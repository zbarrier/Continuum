namespace Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Diagnostics;

/// <summary>
///     Names the activity source catch-up subscriptions trace their batches with. Collect the traces with OpenTelemetry's
///     <c>AddSource</c>.
/// </summary>
/// <remarks>
///     Each batch is one activity with a child activity per attempt to handle it, so the failed attempts of a batch are
///     in the same trace as the one that succeeded. A batch whose events all come from one append continues that append's
///     trace; any other batch starts its own trace, linked to the trace of each append it holds events of.
/// </remarks>
public static class KurrentDBCatchupSubscriptionTracing
{
    /// <summary>
    ///     The name of the <see cref="System.Diagnostics.ActivitySource" /> batches are traced with.
    /// </summary>
    public const string ActivitySourceName = KurrentDBCatchupSubscriptionMetrics.MeterName;
}
