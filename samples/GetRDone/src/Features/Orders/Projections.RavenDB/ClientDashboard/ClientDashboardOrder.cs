using GetRDone.Orders.Abstractions.ReadModels;

namespace GetRDone.Orders.Projections.RavenDB.ClientDashboard;

/// <summary>
///     What the client dashboard's lists show of one order, from the day its draft is started (see
///     <see cref="ClientDashboardProjection"/>). The order is on the client's orders from when it is submitted
///     (<see cref="ClientOrdersOverviewIndex"/>), on its descriptions of work awaiting approval while one waits
///     (<see cref="DescriptionsOfWorkAwaitingApprovalIndex"/>), and on its approver's approved descriptions of work once one
///     is approved (<see cref="ApprovedDescriptionsOfWorkIndex"/>).
/// </summary>
public sealed class ClientDashboardOrder
{
    /// <summary>The document ID, <c>ClientDashboardOrders/{orderId}</c>.</summary>
    public string Id { get; set; } = "";

    /// <summary>The order's tenant, which every query filters on.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The order, as a tenant-qualified order ID.</summary>
    public string OrderId { get; set; } = "";

    /// <summary>The client the order is for, which every query filters on.</summary>
    public string ClientId { get; set; } = "";

    /// <summary>The Loan Officer who started the order, as a tenant user ID.</summary>
    public string StartedByUserId { get; set; } = "";

    /// <summary>The property address on one line.</summary>
    public string PropertyAddress { get; set; } = "";

    /// <summary>The form type ordered.</summary>
    public string FormTypeName { get; set; } = "";

    /// <summary>The order number, once the order has it.</summary>
    public long? OrderNumber { get; set; }

    /// <summary>When the order was submitted; null while it is a draft.</summary>
    public DateTimeOffset? SubmittedAt { get; set; }

    /// <summary>The order's status as the client sees it, from when it is submitted.</summary>
    public ClientOrderStatus? Status { get; set; }

    /// <summary>The description of work waiting for approval, or null when none waits.</summary>
    public string? DescriptionOfWorkId { get; set; }

    /// <summary>The version of the description of work waiting for approval.</summary>
    public int? DescriptionOfWorkVersion { get; set; }

    /// <summary>When the version waiting for approval was submitted; null when none waits.</summary>
    public DateTimeOffset? DescriptionOfWorkSubmittedAt { get; set; }

    /// <summary>The Credit Approver who approved the description of work, as a tenant user ID; null until it is approved.</summary>
    public string? DescriptionOfWorkApprovedByUserId { get; set; }

    /// <summary>The version of the description of work that was approved.</summary>
    public int? ApprovedDescriptionOfWorkVersion { get; set; }

    /// <summary>When the description of work was approved; null until it is approved.</summary>
    public DateTimeOffset? DescriptionOfWorkApprovedAt { get; set; }

    /// <summary>The document ID of an order's document.</summary>
    public static string IdFor(string orderId) => $"ClientDashboardOrders/{orderId}";
}
