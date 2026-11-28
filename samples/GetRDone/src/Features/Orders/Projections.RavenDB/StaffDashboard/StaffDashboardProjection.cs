using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.OrderAggregate;
using GetRDone.Orders.Abstractions.ReadModels;

using Raven.Client.Documents;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Projections.RavenDB.StaffDashboard;

/// <summary>
///     Projects the order events into one <see cref="StaffDashboardOrder"/> per order, which the staff dashboard's lists
///     index. The Subscriptions Worker runs it on the order streams.
/// </summary>
public sealed class StaffDashboardProjection(IDocumentStore store) : RavenDBProjection(store)
{
    protected override async Task ApplyAsync(IAsyncDocumentSession session, IReadOnlyList<object> events, CancellationToken cancellationToken)
    {
        var ids = events.Select(OrderIdOf).OfType<string>().Distinct().Select(StaffDashboardOrder.IdFor).ToArray();
        var orders = await session.LoadAsync<StaffDashboardOrder>(ids, cancellationToken);

        foreach (var evt in events)
        {
            switch (evt)
            {
                case OrderDraftStarted started:
                    TenantKey.Split(started.OrderId, out var tenantId, out _);
                    var order = new StaffDashboardOrder
                    {
                        Id = StaffDashboardOrder.IdFor(started.OrderId),
                        // Order IDs are always tenant-qualified; one that isn't would be on no tenant's lists.
                        TenantId = tenantId ?? "",
                        OrderId = started.OrderId,
                        ClientId = started.ClientId,
                        PropertyAddress = PropertyAddressLine.Format(
                            started.PropertyStreet, started.PropertyCity, started.PropertyState, started.PropertyZip),
                        FormTypeName = started.FormTypeName
                    };
                    if (orders[order.Id] is null)
                    {
                        await session.StoreAsync(order, string.Empty, order.Id, cancellationToken);
                        orders[order.Id] = order;
                    }
                    break;

                case RequestAndPropertySaved saved when orders[StaffDashboardOrder.IdFor(saved.OrderId)] is { } draft:
                    draft.PropertyAddress = PropertyAddressLine.Format(
                        saved.PropertyStreet, saved.PropertyCity, saved.PropertyState, saved.PropertyZip);
                    draft.FormTypeName = saved.FormTypeName;
                    break;

                case OrderNumberAssigned numbered when orders[StaffDashboardOrder.IdFor(numbered.OrderId)] is { } submitted:
                    submitted.OrderNumber = numbered.OrderNumber;
                    break;

                case OrderAssigned assigned when orders[StaffDashboardOrder.IdFor(assigned.OrderId)] is { } unassigned:
                    unassigned.IsAssigned = true;
                    break;
            }
        }
    }

    private static string? OrderIdOf(object evt) => evt switch
    {
        OrderDraftStarted started => started.OrderId,
        RequestAndPropertySaved saved => saved.OrderId,
        OrderNumberAssigned numbered => numbered.OrderId,
        OrderAssigned assigned => assigned.OrderId,
        _ => null
    };
}
