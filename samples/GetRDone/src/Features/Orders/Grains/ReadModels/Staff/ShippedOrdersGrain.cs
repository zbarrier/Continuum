using Continuum.CSharpFunctionalExtensions;
using Continuum.CSharpFunctionalExtensions.Orleans;
using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Projections.RavenDB.StaffDashboard;
using GetRDone.Orders.Projections.RavenDB.UserDirectory;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

using Orleans.Concurrency;

using Raven.Client.Documents;
using Raven.Client.Documents.Queries;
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

                using var session = store.OpenAsyncSession();
                var query = session.Query<StaffDashboardOrder, ShippedOrdersIndex>()
                    .Statistics(out QueryStatistics statistics)
                    .Where(order => order.TenantId == tenantId)
                    .OrderByDescending(order => order.ShippedAt)
                    .ThenBy(order => order.OrderId);
                var rows = await (
                        from order in query
                        let client = RavenQuery.Load<UserDirectoryOrganization>(UserDirectoryOrganization.IdPrefix + order.ClientId)
                        select new
                        {
                            order.OrderId,
                            order.OrderNumber,
                            ClientName = client != null ? client.Name : null,
                            order.PropertyAddress,
                            order.ShippedAt
                        })
                    .Skip(skip)
                    .Take(take)
                    .ToListAsync();

                var orders = rows
                    .Select(row => new ShippedOrder(row.OrderId, row.OrderNumber, row.ClientName, row.PropertyAddress,
                        row.ShippedAt!.Value))
                    .ToArray();
                return Result.Success(new ShippedOrdersPage(orders, (int)statistics.TotalResults));
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }
}
