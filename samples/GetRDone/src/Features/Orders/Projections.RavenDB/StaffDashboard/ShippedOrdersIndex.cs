using Raven.Client.Documents.Indexes;

namespace GetRDone.Orders.Projections.RavenDB.StaffDashboard;

/// <summary>
///     The staff dashboard's Shipped list: the shipped orders. Query it by <see cref="StaffDashboardOrder.TenantId"/> and
///     sort by <see cref="StaffDashboardOrder.ShippedAt"/> descending, then <see cref="StaffDashboardOrder.OrderId"/>.
/// </summary>
/// <remarks>Like every RavenDB index, it is updated shortly after a document is saved, not in the same transaction.</remarks>
public sealed class ShippedOrdersIndex : AbstractIndexCreationTask<StaffDashboardOrder>
{
    public ShippedOrdersIndex()
    {
        Map = orders => from order in orders
                        where order.ShippedAt != null
                        select new { order.TenantId, order.ShippedAt, order.OrderId };
    }

    public override string IndexName => "StaffDashboardOrders/Shipped";
}
