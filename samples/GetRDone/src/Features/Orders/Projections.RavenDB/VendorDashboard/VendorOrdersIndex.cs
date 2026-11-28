using Raven.Client.Documents.Indexes;

namespace GetRDone.Orders.Projections.RavenDB.VendorDashboard;

/// <summary>
///     The vendor dashboard's Orders list: the orders assigned to vendors. Query it by <see cref="Result.TenantId"/> and
///     <see cref="Result.VendorId"/>, and sort by <see cref="Result.VendorDueDate"/>, <see cref="Result.OrderNumberOrMax"/>
///     and <see cref="Result.OrderId"/>, so the orders due first come first and orders without a number come last on a day.
/// </summary>
/// <remarks>Like every RavenDB index, it is updated shortly after a document is saved, not in the same transaction.</remarks>
public sealed class VendorOrdersIndex : AbstractIndexCreationTask<VendorDashboardOrder, VendorOrdersIndex.Result>
{
    public VendorOrdersIndex()
    {
        Map = orders => from order in orders
                        where order.VendorId != null
                        select new Result
                        {
                            TenantId = order.TenantId,
                            VendorId = order.VendorId!,
                            VendorDueDate = order.VendorDueDate,
                            OrderNumberOrMax = order.OrderNumber ?? long.MaxValue,
                            OrderId = order.OrderId
                        };
    }

    public override string IndexName => "VendorDashboardOrders/Assigned";

    /// <summary>The index entry, with the sort key that puts the orders without a number last.</summary>
    public sealed class Result
    {
        public string TenantId { get; set; } = "";
        public string VendorId { get; set; } = "";
        public DateOnly? VendorDueDate { get; set; }
        public long OrderNumberOrMax { get; set; }
        public string OrderId { get; set; } = "";
    }
}
