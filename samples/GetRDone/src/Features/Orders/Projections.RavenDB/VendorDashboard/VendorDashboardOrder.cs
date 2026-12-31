using GetRDone.Orders.Abstractions.ReadModels;

namespace GetRDone.Orders.Projections.RavenDB.VendorDashboard;

/// <summary>
///     What the vendor dashboard's Orders list shows of one order, from the day its draft is started (see
///     <see cref="VendorDashboardProjection"/>). The order is on the list from when it is assigned to a vendor
///     (<see cref="VendorOrdersIndex"/>).
/// </summary>
public sealed class VendorDashboardOrder
{
    /// <summary>The document ID, <c>VendorDashboardOrders/{orderId}</c>.</summary>
    public string Id { get; set; } = "";

    /// <summary>The order's tenant, which every query filters on.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The order, as a tenant-qualified order ID.</summary>
    public string OrderId { get; set; } = "";

    /// <summary>The property address on one line.</summary>
    public string PropertyAddress { get; set; } = "";

    /// <summary>The form type ordered.</summary>
    public string FormTypeName { get; set; } = "";

    /// <summary>The order number, once the order has it.</summary>
    public long? OrderNumber { get; set; }

    /// <summary>The vendor the order is assigned to, which every query filters on; null until it is. An order is assigned to a vendor only once.</summary>
    public string? VendorId { get; set; }

    /// <summary>How far the vendor's work is, from when the order is assigned to it.</summary>
    public VendorOrderStatus? Status { get; set; }

    /// <summary>When the AMC needs the vendor's report, from when the order is assigned to it.</summary>
    public DateOnly? VendorDueDate { get; set; }

    /// <summary>The document ID of an order's document.</summary>
    public static string IdFor(string orderId) => $"VendorDashboardOrders/{orderId}";
}
