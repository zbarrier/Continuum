namespace GetRDone.Orders.Projections.RavenDB.StaffDashboard;

/// <summary>
///     What the staff dashboard's lists show of one order, from the day its draft is started (see
///     <see cref="StaffDashboardProjection"/>). Each list is an index over these documents, such as
///     <see cref="UnassignedOrdersIndex"/>, so an order moves between lists by changing its own document.
/// </summary>
public sealed class StaffDashboardOrder
{
    /// <summary>The document ID, <c>StaffDashboardOrders/{orderId}</c>.</summary>
    public string Id { get; set; } = "";

    /// <summary>The order's tenant, which every query filters on.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The order, as a tenant-qualified order ID.</summary>
    public string OrderId { get; set; } = "";

    /// <summary>The client the order is for, as a tenant-qualified client ID, which queries turn into the client's name.</summary>
    public string ClientId { get; set; } = "";

    /// <summary>The property address on one line.</summary>
    public string PropertyAddress { get; set; } = "";

    /// <summary>The form type ordered.</summary>
    public string FormTypeName { get; set; } = "";

    /// <summary>The order number, once the order has it.</summary>
    public long? OrderNumber { get; set; }

    /// <summary>Whether the order has been assigned to one of the AMC's staff.</summary>
    public bool IsAssigned { get; set; }

    /// <summary>The document ID of an order's document.</summary>
    public static string IdFor(string orderId) => $"StaffDashboardOrders/{orderId}";
}
