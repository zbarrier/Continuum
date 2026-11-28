using Continuum.CSharpFunctionalExtensions;
using Continuum.CSharpFunctionalExtensions.Orleans;
using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Projections.RavenDB.VendorDashboard;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

using Orleans.Concurrency;

using Raven.Client.Documents;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>
///     Reads the vendor dashboard's Orders list from RavenDB's <see cref="VendorOrdersIndex"/>, which the Subscriptions
///     Worker's <see cref="VendorDashboardProjection"/> keeps, returning only the signed-in vendor user's vendor's orders.
/// </summary>
/// <remarks>It works like the <see cref="UnassignedOrdersGrain"/>: a stateless worker keyed <c>{tenantId}|default</c>.</remarks>
[StatelessWorker]
[GrainType("vendorOrders")]
[Authorize]
public sealed class VendorOrdersGrain(IDocumentStore store, ILogger<VendorOrdersGrain> logger) : Grain, IVendorOrdersGrain
{
    public async Task<Result<VendorOrdersPage>> GetOrdersAsync(int skip, int take)
    {
        return await ReadModelPages.EnsureValidPage(skip, take)
            .BindTry(async () =>
            {
                TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);
                var names = await UserDirectoryNames.LoadAsync(GrainFactory, tenantId);

                return await this.GetCurrentVendorId(names, tenantId).Bind(async vendorId =>
                {
                    using var session = store.OpenAsyncSession();
                    var documents = await session.Query<VendorOrdersIndex.Result, VendorOrdersIndex>()
                        .Statistics(out QueryStatistics statistics)
                        .Where(order => order.TenantId == tenantId && order.VendorId == vendorId)
                        .OrderBy(order => order.VendorDueDate)
                        .ThenBy(order => order.OrderNumberOrMax)
                        .ThenBy(order => order.OrderId)
                        .Skip(skip)
                        .Take(take)
                        .OfType<VendorDashboardOrder>()
                        .ToListAsync();

                    var orders = documents
                        .Select(order => new VendorOrder(order.OrderId, order.OrderNumber, order.PropertyAddress,
                            order.FormTypeName, order.Status!.Value, order.VendorDueDate!.Value))
                        .ToArray();
                    return Result.Success(new VendorOrdersPage(orders, (int)statistics.TotalResults));
                });
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }
}
