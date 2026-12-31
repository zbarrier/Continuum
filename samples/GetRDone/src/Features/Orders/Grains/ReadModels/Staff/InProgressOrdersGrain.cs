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
///     Reads the staff dashboard's In progress list from RavenDB's <see cref="InProgressOrdersIndex"/>, which the
///     Subscriptions Worker's <see cref="StaffDashboardProjection"/> keeps.
/// </summary>
/// <remarks>
///     It works like the <see cref="UnassignedOrdersGrain"/>: a stateless worker keyed <c>{tenantId}|default</c>, whose
///     query also loads the assignee's name (<see cref="UserDirectoryUser"/>).
/// </remarks>
[StatelessWorker]
[GrainType("inProgressOrders")]
[Authorize]
public sealed class InProgressOrdersGrain(IDocumentStore store, ILogger<InProgressOrdersGrain> logger) : Grain, IInProgressOrdersGrain
{
    public async Task<Result<InProgressOrdersPage>> GetOrdersAsync(int skip, int take)
    {
        return await this.EnsureStaff()
            .Bind(() => ReadModelPages.EnsureValidPage(skip, take))
            .BindTry(async () =>
            {
                TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);

                using var session = store.OpenAsyncSession();
                var query = session.Query<InProgressOrdersIndex.Result, InProgressOrdersIndex>()
                    .Statistics(out QueryStatistics statistics)
                    .Where(order => order.TenantId == tenantId)
                    .OrderBy(order => order.HasNoDueDate)
                    .ThenBy(order => order.DueDate)
                    .ThenBy(order => order.OrderNumberOrMax)
                    .ThenBy(order => order.OrderId)
                    .OfType<StaffDashboardOrder>();
                var rows = await (
                        from order in query
                        let client = RavenQuery.Load<UserDirectoryOrganization>(UserDirectoryOrganization.IdPrefix + order.ClientId)
                        let assignee = RavenQuery.Load<UserDirectoryUser>(UserDirectoryUser.IdPrefix + order.AssignedToUserId)
                        select new
                        {
                            order.OrderId,
                            order.OrderNumber,
                            ClientName = client != null ? client.Name : null,
                            order.PropertyAddress,
                            order.AssignedToUserId,
                            AssignedToName = assignee != null ? assignee.DisplayName : null,
                            order.Status,
                            order.DueDate
                        })
                    .Skip(skip)
                    .Take(take)
                    .ToListAsync();

                var orders = rows
                    .Select(row => new InProgressOrder(row.OrderId, row.OrderNumber, row.ClientName, row.PropertyAddress,
                        row.AssignedToUserId!, row.AssignedToName, row.Status!.Value, row.DueDate))
                    .ToArray();
                return Result.Success(new InProgressOrdersPage(orders, (int)statistics.TotalResults));
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }
}
