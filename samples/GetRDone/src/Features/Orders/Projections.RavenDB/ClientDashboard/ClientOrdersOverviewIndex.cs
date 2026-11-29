using Raven.Client.Documents.Indexes;

namespace GetRDone.Orders.Projections.RavenDB.ClientDashboard;

/// <summary>
///     The ClientOrdersOverview list: a client's submitted orders, which its Chief Lending Officer sees. Query it by
///     <see cref="ClientDashboardOrder.TenantId"/> and <see cref="ClientDashboardOrder.ClientId"/>, and sort by
///     <see cref="ClientDashboardOrder.SubmittedAt"/> descending, then <see cref="ClientDashboardOrder.OrderId"/>.
/// </summary>
/// <remarks>Like every RavenDB index, it is updated shortly after a document is saved, not in the same transaction.</remarks>
public sealed class ClientOrdersOverviewIndex : AbstractIndexCreationTask<ClientDashboardOrder>
{
    public ClientOrdersOverviewIndex()
    {
        Map = orders => from order in orders
                        where order.SubmittedAt != null
                        select new { order.TenantId, order.ClientId, order.SubmittedAt, order.OrderId };
    }

    public override string IndexName => "ClientDashboardOrders/Submitted";
}
