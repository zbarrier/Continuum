using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.OrderAggregate;
using GetRDone.Orders.Abstractions.ReadModels;

using Raven.Client.Documents;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Projections.RavenDB.ClientDashboard;

/// <summary>
///     Projects the order events into one <see cref="ClientDashboardOrder"/> per order, which the client dashboard's lists
///     index. The Subscriptions Worker runs it on the order streams. The client doesn't see the delivered report, so it
///     ignores <see cref="ReportDelivered"/>: the status stays Inspection completed until the order ships.
/// </summary>
public sealed class ClientDashboardProjection(IDocumentStore store) : RavenDBProjection(store)
{
    protected override async Task ApplyAsync(IAsyncDocumentSession session, IReadOnlyList<object> events, CancellationToken cancellationToken)
    {
        var ids = events.Select(OrderIdOf).OfType<string>().Distinct().Select(ClientDashboardOrder.IdFor).ToArray();
        var orders = await session.LoadAsync<ClientDashboardOrder>(ids, cancellationToken);

        foreach (var evt in events)
        {
            switch (evt)
            {
                case OrderDraftStarted started:
                    TenantKey.Split(started.OrderId, out var tenantId, out _);
                    var order = new ClientDashboardOrder
                    {
                        Id = ClientDashboardOrder.IdFor(started.OrderId),
                        // Order IDs are always tenant-qualified; one that isn't would be on no tenant's lists.
                        TenantId = tenantId ?? "",
                        OrderId = started.OrderId,
                        ClientId = started.ClientId,
                        StartedByUserId = started.InitiatedBy,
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

                case RequestAndPropertySaved saved when orders[ClientDashboardOrder.IdFor(saved.OrderId)] is { } draft:
                    draft.PropertyAddress = PropertyAddressLine.Format(
                        saved.PropertyStreet, saved.PropertyCity, saved.PropertyState, saved.PropertyZip);
                    draft.FormTypeName = saved.FormTypeName;
                    break;

                case OrderSubmitted submitted when orders[ClientDashboardOrder.IdFor(submitted.OrderId)] is { SubmittedAt: null } draft:
                    draft.SubmittedAt = submitted.OccurredAt;
                    draft.Status = ClientOrderStatus.Submitted;
                    break;

                case OrderNumberAssigned numbered when orders[ClientDashboardOrder.IdFor(numbered.OrderId)] is { } numberedOrder:
                    numberedOrder.OrderNumber = numbered.OrderNumber;
                    break;

                case OrderAssigned assigned:
                    SetStatus(orders, assigned.OrderId, ClientOrderStatus.Assigned);
                    break;

                case OrderAcknowledged acknowledged:
                    SetStatus(orders, acknowledged.OrderId, ClientOrderStatus.Acknowledged);
                    break;

                // A revision replaces the version waiting for approval.
                case DescriptionOfWorkSubmitted dowSubmitted when Submitted(orders, dowSubmitted.OrderId) is { } awaiting:
                    awaiting.Status = ClientOrderStatus.DescriptionOfWorkAwaitingApproval;
                    awaiting.DescriptionOfWorkId = dowSubmitted.DescriptionOfWorkId;
                    awaiting.DescriptionOfWorkVersion = dowSubmitted.DescriptionOfWorkVersion;
                    awaiting.DescriptionOfWorkSubmittedAt = dowSubmitted.OccurredAt;
                    break;

                case DescriptionOfWorkApproved approved when Submitted(orders, approved.OrderId) is { } approvedOrder:
                    approvedOrder.Status = ClientOrderStatus.DescriptionOfWorkApproved;
                    approvedOrder.DescriptionOfWorkApprovedByUserId = approved.ApproverUserId;
                    approvedOrder.ApprovedDescriptionOfWorkVersion = approved.DescriptionOfWorkVersion;
                    approvedOrder.DescriptionOfWorkApprovedAt = approved.OccurredAt;
                    approvedOrder.DescriptionOfWorkId = null;
                    approvedOrder.DescriptionOfWorkVersion = null;
                    approvedOrder.DescriptionOfWorkSubmittedAt = null;
                    break;

                case VendorAssigned vendorAssigned:
                    SetStatus(orders, vendorAssigned.OrderId, ClientOrderStatus.VendorAssigned);
                    break;

                case InspectionScheduled scheduled:
                    SetStatus(orders, scheduled.OrderId, ClientOrderStatus.InspectionScheduled);
                    break;

                case InspectionCompleted completed:
                    SetStatus(orders, completed.OrderId, ClientOrderStatus.InspectionCompleted);
                    break;

                case OrderShipped shipped when Submitted(orders, shipped.OrderId) is { } shippedOrder:
                    shippedOrder.Status = ClientOrderStatus.Shipped;
                    shippedOrder.OrderNumber = shipped.OrderNumber ?? shippedOrder.OrderNumber;
                    break;
            }
        }
    }

    /// <summary>The order's document once it is submitted, the orders the client's lists show.</summary>
    private static ClientDashboardOrder? Submitted(Dictionary<string, ClientDashboardOrder> orders, string orderId)
        => orders[ClientDashboardOrder.IdFor(orderId)] is { SubmittedAt: not null } order ? order : null;

    private static void SetStatus(Dictionary<string, ClientDashboardOrder> orders, string orderId, ClientOrderStatus status)
    {
        if (Submitted(orders, orderId) is { } order)
        {
            order.Status = status;
        }
    }

    private static string? OrderIdOf(object evt) => evt switch
    {
        OrderDraftStarted started => started.OrderId,
        RequestAndPropertySaved saved => saved.OrderId,
        OrderSubmitted submitted => submitted.OrderId,
        OrderNumberAssigned numbered => numbered.OrderId,
        OrderAssigned assigned => assigned.OrderId,
        OrderAcknowledged acknowledged => acknowledged.OrderId,
        DescriptionOfWorkSubmitted submitted => submitted.OrderId,
        DescriptionOfWorkApproved approved => approved.OrderId,
        VendorAssigned vendorAssigned => vendorAssigned.OrderId,
        InspectionScheduled scheduled => scheduled.OrderId,
        InspectionCompleted completed => completed.OrderId,
        OrderShipped shipped => shipped.OrderId,
        _ => null
    };
}
