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

                case OrderAssigned assigned when orders[StaffDashboardOrder.IdFor(assigned.OrderId)] is { AssignedToUserId: null } unassigned:
                    unassigned.AssignedToUserId = assigned.AssignedToUserId;
                    unassigned.Status = StaffOrderStatus.Assigned;
                    break;

                case OrderAcknowledged acknowledged:
                    SetStatus(orders, acknowledged.OrderId, StaffOrderStatus.Acknowledged);
                    break;

                case DescriptionOfWorkSubmitted submitted:
                    SetStatus(orders, submitted.OrderId, StaffOrderStatus.DescriptionOfWorkAwaitingApproval);
                    break;

                case DescriptionOfWorkApproved approved:
                    SetStatus(orders, approved.OrderId, StaffOrderStatus.DescriptionOfWorkApproved);
                    break;

                case VendorAssigned vendorAssigned when InProgress(orders, vendorAssigned.OrderId) is { } inProgress:
                    inProgress.Status = StaffOrderStatus.VendorAssigned;
                    inProgress.DueDate = vendorAssigned.DueDate;
                    break;

                case InspectionScheduled scheduled:
                    SetStatus(orders, scheduled.OrderId, StaffOrderStatus.InspectionScheduled);
                    break;

                case InspectionCompleted completed:
                    SetStatus(orders, completed.OrderId, StaffOrderStatus.InspectionCompleted);
                    break;

                case ReportDelivered delivered:
                    SetStatus(orders, delivered.OrderId, StaffOrderStatus.ReportDelivered);
                    break;

                case OrderShipped shipped when orders[StaffDashboardOrder.IdFor(shipped.OrderId)] is { ShippedAt: null } unshipped:
                    unshipped.ShippedAt = shipped.OccurredAt;
                    unshipped.Status = StaffOrderStatus.Shipped;
                    unshipped.OrderNumber = shipped.OrderNumber ?? unshipped.OrderNumber;
                    break;
            }
        }
    }

    /// <summary>The order's document while it is assigned and not shipped yet, the orders whose status the staff follow.</summary>
    private static StaffDashboardOrder? InProgress(Dictionary<string, StaffDashboardOrder> orders, string orderId)
        => orders[StaffDashboardOrder.IdFor(orderId)] is { AssignedToUserId: not null, ShippedAt: null } order ? order : null;

    private static void SetStatus(Dictionary<string, StaffDashboardOrder> orders, string orderId, StaffOrderStatus status)
    {
        if (InProgress(orders, orderId) is { } order)
        {
            order.Status = status;
        }
    }

    private static string? OrderIdOf(object evt) => evt switch
    {
        OrderDraftStarted started => started.OrderId,
        RequestAndPropertySaved saved => saved.OrderId,
        OrderNumberAssigned numbered => numbered.OrderId,
        OrderAssigned assigned => assigned.OrderId,
        OrderAcknowledged acknowledged => acknowledged.OrderId,
        DescriptionOfWorkSubmitted submitted => submitted.OrderId,
        DescriptionOfWorkApproved approved => approved.OrderId,
        VendorAssigned vendorAssigned => vendorAssigned.OrderId,
        InspectionScheduled scheduled => scheduled.OrderId,
        InspectionCompleted completed => completed.OrderId,
        ReportDelivered delivered => delivered.OrderId,
        OrderShipped shipped => shipped.OrderId,
        _ => null
    };
}
