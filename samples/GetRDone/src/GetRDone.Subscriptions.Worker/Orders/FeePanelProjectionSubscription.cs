using Continuum.Streaming;
using Continuum.Streaming.Orleans.KurrentDB;
using Continuum.Streaming.Orleans.KurrentDB.Extensions;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Configuration;

using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.FeePanel;

using KurrentDB.Client;

using Raven.Client.Exceptions;

namespace GetRDone.Subscriptions.Worker.Orders;

/// <summary>
///     Reads the vendor streams and projects the registered vendors into the fee panel's RavenDB documents (see
///     <see cref="FeePanelProjection"/>). It works like the <see cref="StaffDashboardProjectionSubscription"/>, with its own
///     checkpoint.
/// </summary>
public sealed class FeePanelProjectionSubscription(IServiceProvider serviceProvider, FeePanelProjection projection)
    : KurrentDBAllStreamCatchupSubscription<FeePanelProjectionSubscription, KurrentDBCatchupSubscriptionOptions>(serviceProvider)
{
    public override IEventFilter? Filter => StreamFilter.Prefix("vendor-");

    protected override Task OnNextBatchAsync(List<IStreamedEvent<object>> streamEvents)
        => projection.ProjectAsync(SubscriptionName, KurrentDBStreamedEventConversions.DefaultPartitionId,
            streamEvents
                .Select(streamEvent => new ProjectedEvent(
                    streamEvent.Cursor.ToKurrentDBPosition(streamEvent.StreamName.Value), streamEvent.Event))
                .ToArray());

    /// <summary>
    ///     Retries every RavenDB failure, including a concurrent save by another writer, so the batch waits until RavenDB
    ///     is back rather than stopping the subscription.
    /// </summary>
    protected override bool IsTransient(Exception exception)
        => exception is RavenException || base.IsTransient(exception);
}
