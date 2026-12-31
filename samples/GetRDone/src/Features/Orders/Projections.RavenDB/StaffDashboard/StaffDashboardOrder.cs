using GetRDone.Orders.Abstractions.ReadModels;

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

    /// <summary>
    ///     The client the order is for, as a tenant-qualified client ID, which queries turn into the client's name by loading its
    ///     <see cref="UserDirectory.UserDirectoryOrganization"/>.
    /// </summary>
    public string ClientId { get; set; } = "";

    /// <summary>The property address on one line.</summary>
    public string PropertyAddress { get; set; } = "";

    /// <summary>The form type ordered.</summary>
    public string FormTypeName { get; set; } = "";

    /// <summary>The order number, once the order has it.</summary>
    public long? OrderNumber { get; set; }

    /// <summary>
    ///     The staff member the order is assigned to, as a tenant user ID, which queries turn into their name by loading their
    ///     <see cref="UserDirectory.UserDirectoryUser"/>; null until the order is assigned. An order is assigned only once.
    /// </summary>
    public string? AssignedToUserId { get; set; }

    /// <summary>How far the order is, from when it is assigned.</summary>
    public StaffOrderStatus? Status { get; set; }

    /// <summary>When the client gets the report, from when the order is assigned to a vendor.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>When the AMC shipped the report, which completes the order.</summary>
    public DateTimeOffset? ShippedAt { get; set; }

    /// <summary>The document ID of an order's document.</summary>
    public static string IdFor(string orderId) => $"StaffDashboardOrders/{orderId}";
}
