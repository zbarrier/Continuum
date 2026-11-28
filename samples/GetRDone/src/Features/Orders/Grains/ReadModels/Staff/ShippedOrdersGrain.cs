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
///     Reads the staff dashboard's Shipped list from RavenDB's <see cref="ShippedOrdersIndex"/>, which the Subscriptions
///     Worker's <see cref="StaffDashboardProjection"/> keeps.
/// </summary>
/// <remarks>It works like the <see cref="UnassignedOrdersGrain"/>: a stateless worker keyed <c>{tenantId}|default</c>.</remarks>
[StatelessWorker]
[GrainType("shippedOrders")]
[Authorize]
public sealed class ShippedOrdersGrain(IDocumentStore store, ILogger<ShippedOrdersGrain> logger) : Grain, IShippedOrdersGrain
{
    public async Task<Result<ShippedOrdersPage>> GetOrdersAsync(int skip, int take)
    {
        return await this.EnsureStaff()
            .Bind(() => ReadModelPages.EnsureValidPage(skip, take))
            .BindTry(async () =>
            {
                TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);
                var names = await UserDirectoryNames.LoadAsync(GrainFactory, tenantId);

                using var session = store.OpenAsyncSession();
                var documents = await session.Query<StaffDashboardOrder, ShippedOrdersIndex>()
                    .Statistics(out QueryStatistics statistics)
                    .Where(order => order.TenantId == tenantId)
                    .OrderByDescending(order => order.ShippedAt)
                    .ThenBy(order => order.OrderId)
                    .Skip(skip)
                    .Take(take)
                    .ToListAsync();

                var orders = documents
                    .Select(order => new ShippedOrder(order.OrderId, order.OrderNumber, names.ClientName(order.ClientId),
                        order.PropertyAddress, order.ShippedAt!.Value))
                    .ToArray();
                return Result.Success(new ShippedOrdersPage(orders, (int)statistics.TotalResults));
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }
}
