using Raven.Client.Documents.Indexes;

namespace GetRDone.Orders.Projections.RavenDB.StaffDashboard;

/// <summary>
///     The staff dashboard's In progress list: the orders that are assigned and not shipped yet. Query it by
///     <see cref="Result.TenantId"/> and sort by <see cref="Result.HasNoDueDate"/>, <see cref="Result.DueDate"/>,
///     <see cref="Result.OrderNumberOrMax"/> and <see cref="Result.OrderId"/>, so the orders due first come first and the
///     orders without a due date yet come last, by order number.
/// </summary>
/// <remarks>Like every RavenDB index, it is updated shortly after a document is saved, not in the same transaction.</remarks>
public sealed class InProgressOrdersIndex : AbstractIndexCreationTask<StaffDashboardOrder, InProgressOrdersIndex.Result>
{
    public InProgressOrdersIndex()
    {
        Map = orders => from order in orders
                        where order.AssignedToUserId != null && order.ShippedAt == null
                        select new Result
                        {
                            TenantId = order.TenantId,
                            HasNoDueDate = order.DueDate == null,
                            DueDate = order.DueDate,
                            OrderNumberOrMax = order.OrderNumber ?? long.MaxValue,
                            OrderId = order.OrderId
                        };
    }

    public override string IndexName => "StaffDashboardOrders/InProgress";

    /// <summary>The index entry, with the sort keys that put the orders without a due date or number last.</summary>
    public sealed class Result
    {
        public string TenantId { get; set; } = "";
        public bool HasNoDueDate { get; set; }
        public DateOnly? DueDate { get; set; }
        public long OrderNumberOrMax { get; set; }
        public string OrderId { get; set; } = "";
    }
}
