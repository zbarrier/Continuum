using Raven.Client.Documents.Indexes;

namespace GetRDone.Orders.Projections.RavenDB.ClientDashboard;

/// <summary>
///     The DescriptionsOfWorkAwaitingApproval list: a client's orders whose description of work waits for approval, which
///     its Credit Approvers see. Query it by <see cref="ClientDashboardOrder.TenantId"/> and
///     <see cref="ClientDashboardOrder.ClientId"/>, and sort by <see cref="ClientDashboardOrder.DescriptionOfWorkSubmittedAt"/>,
///     then <see cref="ClientDashboardOrder.OrderId"/>, so the one waiting longest comes first.
/// </summary>
/// <remarks>Like every RavenDB index, it is updated shortly after a document is saved, not in the same transaction.</remarks>
public sealed class DescriptionsOfWorkAwaitingApprovalIndex : AbstractIndexCreationTask<ClientDashboardOrder>
{
    public DescriptionsOfWorkAwaitingApprovalIndex()
    {
        Map = orders => from order in orders
                        where order.DescriptionOfWorkSubmittedAt != null
                        select new { order.TenantId, order.ClientId, order.DescriptionOfWorkSubmittedAt, order.OrderId };
    }

    public override string IndexName => "ClientDashboardOrders/DescriptionOfWorkAwaitingApproval";
}
