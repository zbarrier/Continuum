using Raven.Client.Documents.Indexes;

namespace GetRDone.Orders.Projections.RavenDB.ClientDashboard;

/// <summary>
///     The ApprovedDescriptionsOfWork list: the orders whose description of work a Credit Approver approved. Query it by
///     <see cref="ClientDashboardOrder.TenantId"/> and <see cref="ClientDashboardOrder.DescriptionOfWorkApprovedByUserId"/>,
///     and sort by <see cref="ClientDashboardOrder.DescriptionOfWorkApprovedAt"/> descending, then
///     <see cref="ClientDashboardOrder.OrderId"/>, so the most recent approval comes first.
/// </summary>
/// <remarks>Like every RavenDB index, it is updated shortly after a document is saved, not in the same transaction.</remarks>
public sealed class ApprovedDescriptionsOfWorkIndex : AbstractIndexCreationTask<ClientDashboardOrder>
{
    public ApprovedDescriptionsOfWorkIndex()
    {
        Map = orders => from order in orders
                        where order.DescriptionOfWorkApprovedByUserId != null
                        select new { order.TenantId, order.DescriptionOfWorkApprovedByUserId, order.DescriptionOfWorkApprovedAt, order.OrderId };
    }

    public override string IndexName => "ClientDashboardOrders/DescriptionOfWorkApproved";
}
