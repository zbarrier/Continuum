using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.OrderAggregate;
using GetRDone.Orders.Abstractions.ReadModels;

using Raven.Client.Documents;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Projections.RavenDB.VendorDashboard;

/// <summary>
///     Projects the order events into one <see cref="VendorDashboardOrder"/> per order, which the vendor dashboard's Orders
///     list indexes. The Subscriptions Worker runs it on the order streams. The vendor's part ends at the delivered report,
///     so it ignores <see cref="OrderShipped"/>.
/// </summary>
public sealed class VendorDashboardProjection(IDocumentStore store) : RavenDBProjection(store)
{
    protected override async Task ApplyAsync(IAsyncDocumentSession session, IReadOnlyList<object> events, CancellationToken cancellationToken)
    {
        var ids = events.Select(OrderIdOf).OfType<string>().Distinct().Select(VendorDashboardOrder.IdFor).ToArray();
        var orders = await session.LoadAsync<VendorDashboardOrder>(ids, cancellationToken);

        foreach (var evt in events)
        {
            switch (evt)
            {
                case OrderDraftStarted started:
                    TenantKey.Split(started.OrderId, out var tenantId, out _);
                    var order = new VendorDashboardOrder
                    {
                        Id = VendorDashboardOrder.IdFor(started.OrderId),
                        // Order IDs are always tenant-qualified; one that isn't would be on no tenant's lists.
                        TenantId = tenantId ?? "",
                        OrderId = started.OrderId,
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

                case RequestAndPropertySaved saved when orders[VendorDashboardOrder.IdFor(saved.OrderId)] is { } draft:
                    draft.PropertyAddress = PropertyAddressLine.Format(
                        saved.PropertyStreet, saved.PropertyCity, saved.PropertyState, saved.PropertyZip);
                    draft.FormTypeName = saved.FormTypeName;
                    break;

                case OrderNumberAssigned numbered when orders[VendorDashboardOrder.IdFor(numbered.OrderId)] is { } submitted:
                    submitted.OrderNumber = numbered.OrderNumber;
                    break;

                case VendorAssigned assigned when orders[VendorDashboardOrder.IdFor(assigned.OrderId)] is { VendorId: null } unassigned:
                    unassigned.VendorId = assigned.VendorId;
                    unassigned.Status = VendorOrderStatus.Assigned;
                    unassigned.VendorDueDate = assigned.VendorDueDate;
                    unassigned.OrderNumber ??= assigned.OrderNumber;
                    break;

                case InspectionScheduled scheduled:
                    SetStatus(orders, scheduled.OrderId, VendorOrderStatus.InspectionScheduled);
                    break;

                case InspectionCompleted completed:
                    SetStatus(orders, completed.OrderId, VendorOrderStatus.InspectionCompleted);
                    break;

                case ReportDelivered delivered:
                    SetStatus(orders, delivered.OrderId, VendorOrderStatus.ReportDelivered);
                    break;
            }
        }
    }

    /// <summary>Sets the status of an order that is assigned to a vendor.</summary>
    private static void SetStatus(Dictionary<string, VendorDashboardOrder> orders, string orderId, VendorOrderStatus status)
    {
        if (orders[VendorDashboardOrder.IdFor(orderId)] is { VendorId: not null } order)
        {
            order.Status = status;
        }
    }

    private static string? OrderIdOf(object evt) => evt switch
    {
        OrderDraftStarted started => started.OrderId,
        RequestAndPropertySaved saved => saved.OrderId,
        OrderNumberAssigned numbered => numbered.OrderId,
        VendorAssigned assigned => assigned.OrderId,
        InspectionScheduled scheduled => scheduled.OrderId,
        InspectionCompleted completed => completed.OrderId,
        ReportDelivered delivered => delivered.OrderId,
        _ => null
    };
}
