using Continuum.Streaming;
using Continuum.Streaming.Orleans.KurrentDB;
using Continuum.Streaming.Orleans.KurrentDB.Extensions;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Configuration;

using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.UserDirectory;

using KurrentDB.Client;

using Raven.Client.Exceptions;

namespace GetRDone.Subscriptions.Worker.Orders;

/// <summary>
///     Reads the tenant, client, vendor and user streams and projects them into the user directory's RavenDB documents
///     (see <see cref="UserDirectoryProjection"/>). It works like the <see cref="StaffDashboardProjectionSubscription"/>,
///     with its own checkpoint.
/// </summary>
public sealed class UserDirectoryProjectionSubscription(IServiceProvider serviceProvider, UserDirectoryProjection projection)
    : KurrentDBAllStreamCatchupSubscription<UserDirectoryProjectionSubscription, KurrentDBCatchupSubscriptionOptions>(serviceProvider)
{
    public override IEventFilter? Filter => StreamFilter.Prefix("tenant-", "client-", "vendor-", "user-");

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
