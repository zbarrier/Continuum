using Continuum.CSharpFunctionalExtensions;
using Continuum.CSharpFunctionalExtensions.Orleans;
using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Projections.RavenDB.StaffDashboard;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

using Orleans.Concurrency;

using Raven.Client.Documents;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>
///     Reads the staff dashboard's Unassigned list from RavenDB's <see cref="UnassignedOrdersIndex"/>, which the
///     Subscriptions Worker's <see cref="StaffDashboardProjection"/> keeps.
/// </summary>
/// <remarks>
///     A stateless worker keyed <c>{tenantId}|default</c>, so the tenant isolation filters check its key like any grain's,
///     and it reads only its own tenant's orders. The list is eventually consistent: RavenDB updates the index shortly after
///     the projection saves an order.
/// </remarks>
[StatelessWorker]
[GrainType("unassignedOrders")]
[Authorize]
public sealed class UnassignedOrdersGrain(IDocumentStore store, ILogger<UnassignedOrdersGrain> logger) : Grain, IUnassignedOrdersGrain
{
    public async Task<Result<UnassignedOrdersPage>> GetOrdersAsync(int skip, int take)
    {
        return await this.EnsureStaff()
            .Bind(() => ReadModelPages.EnsureValidPage(skip, take))
            .BindTry(async () =>
            {
                TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);
                var names = await UserDirectoryNames.LoadAsync(GrainFactory, tenantId);

                using var session = store.OpenAsyncSession();
                var documents = await session.Query<StaffDashboardOrder, UnassignedOrdersIndex>()
                    .Statistics(out QueryStatistics statistics)
                    .Where(order => order.TenantId == tenantId)
                    .OrderBy(order => order.OrderNumber)
                    .Skip(skip)
                    .Take(take)
                    .ToListAsync();

                var orders = documents
                    .Select(order => new UnassignedOrder(order.OrderId, order.OrderNumber!.Value, names.ClientName(order.ClientId),
                        order.PropertyAddress, order.FormTypeName))
                    .ToArray();
                return Result.Success(new UnassignedOrdersPage(orders, (int)statistics.TotalResults));
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }
}
