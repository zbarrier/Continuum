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
///     Reads the staff dashboard's Unassigned list from RavenDB's <see cref="UnassignedOrdersIndex"/>, which the
///     Subscriptions Worker's <see cref="StaffDashboardProjection"/> keeps.
/// </summary>
/// <remarks>
///     A stateless worker keyed <c>{tenantId}|default</c>, so the tenant isolation filters check its key like any grain's,
///     and it reads only its own tenant's orders. The list is eventually consistent: RavenDB updates the index shortly after
///     the projection saves an order. The query loads each order's client name from the user directory's documents
///     (<see cref="UserDirectoryOrganization"/>) as it returns the page, so names are current without reading the whole
///     directory; a client the directory doesn't know yet has no name.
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

                using var session = store.OpenAsyncSession();
                var query = session.Query<StaffDashboardOrder, UnassignedOrdersIndex>()
                    .Statistics(out QueryStatistics statistics)
                    .Where(order => order.TenantId == tenantId)
                    .OrderBy(order => order.OrderNumber);
                var rows = await (
                        from order in query
                        let client = RavenQuery.Load<UserDirectoryOrganization>(UserDirectoryOrganization.IdPrefix + order.ClientId)
                        select new
                        {
                            order.OrderId,
                            order.OrderNumber,
                            ClientName = client != null ? client.Name : null,
                            order.PropertyAddress,
                            order.FormTypeName
                        })
                    .Skip(skip)
                    .Take(take)
                    .ToListAsync();

                var orders = rows
                    .Select(row => new UnassignedOrder(row.OrderId, row.OrderNumber!.Value, row.ClientName, row.PropertyAddress,
                        row.FormTypeName))
                    .ToArray();
                return Result.Success(new UnassignedOrdersPage(orders, (int)statistics.TotalResults));
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }
}
