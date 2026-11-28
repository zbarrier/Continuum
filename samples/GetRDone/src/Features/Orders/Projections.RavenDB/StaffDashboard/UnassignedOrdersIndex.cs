using Raven.Client.Documents.Indexes;

namespace GetRDone.Orders.Projections.RavenDB.StaffDashboard;

/// <summary>
///     The staff dashboard's Unassigned list: the orders that have their number and nobody assigned yet. Query it by
///     <see cref="StaffDashboardOrder.TenantId"/> and sort by <see cref="StaffDashboardOrder.OrderNumber"/>.
/// </summary>
/// <remarks>Like every RavenDB index, it is updated shortly after a document is saved, not in the same transaction.</remarks>
public sealed class UnassignedOrdersIndex : AbstractIndexCreationTask<StaffDashboardOrder>
{
    public UnassignedOrdersIndex()
    {
        Map = orders => from order in orders
                        where order.OrderNumber != null && order.AssignedToUserId == null
                        select new { order.TenantId, order.OrderNumber };
    }

    public override string IndexName => "StaffDashboardOrders/Unassigned";
}
