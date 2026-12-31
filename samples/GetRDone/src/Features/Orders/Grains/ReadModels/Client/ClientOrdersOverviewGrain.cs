using System.Net;

using Continuum.CSharpFunctionalExtensions;
using Continuum.CSharpFunctionalExtensions.Orleans;
using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Projections.RavenDB.ClientDashboard;
using GetRDone.Orders.Projections.RavenDB.UserDirectory;
using GetRDone.SharedKernel;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

using Orleans.Concurrency;

using Raven.Client.Documents;
using Raven.Client.Documents.Queries;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>
///     Reads the ClientOrdersOverview list from RavenDB's <see cref="ClientOrdersOverviewIndex"/>, which the Subscriptions
///     Worker's <see cref="ClientDashboardProjection"/> keeps, returning only the signed-in Chief Lending Officer's client's
///     orders.
/// </summary>
/// <remarks>
///     It works like the <see cref="VendorOrdersGrain"/>: a stateless worker keyed <c>{tenantId}|default</c>, whose query
///     also loads the name of who started each order (<see cref="UserDirectoryUser"/>).
/// </remarks>
[StatelessWorker]
[GrainType("clientOrdersOverview")]
[Authorize]
public sealed class ClientOrdersOverviewGrain(IDocumentStore store, ILogger<ClientOrdersOverviewGrain> logger)
    : Grain, IClientOrdersOverviewGrain
{
    public async Task<Result<ClientOrdersOverviewPage>> GetOrdersAsync(int skip, int take)
    {
        return await ReadModelPages.EnsureValidPage(skip, take)
            .BindTry(async () =>
            {
                TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);

                return await (await this.GetCurrentClientUserAsync(GrainFactory, tenantId, Denied))
                    .Ensure(user => user.Roles.Contains(UserRoles.ClientChiefLendingOfficer), _ => Denied())
                    .Bind(async user =>
                    {
                        var clientId = user.OrganizationId;
                        using var session = store.OpenAsyncSession();
                        var query = session.Query<ClientDashboardOrder, ClientOrdersOverviewIndex>()
                            .Statistics(out QueryStatistics statistics)
                            .Where(order => order.TenantId == tenantId && order.ClientId == clientId)
                            .OrderByDescending(order => order.SubmittedAt)
                            .ThenBy(order => order.OrderId);
                        var rows = await (
                                from order in query
                                let startedBy = RavenQuery.Load<UserDirectoryUser>(UserDirectoryUser.IdPrefix + order.StartedByUserId)
                                select new
                                {
                                    order.OrderId,
                                    order.OrderNumber,
                                    order.PropertyAddress,
                                    order.FormTypeName,
                                    order.Status,
                                    order.StartedByUserId,
                                    StartedByName = startedBy != null ? startedBy.DisplayName : null,
                                    order.SubmittedAt
                                })
                            .Skip(skip)
                            .Take(take)
                            .ToListAsync();

                        var orders = rows
                            .Select(row => new ClientOverviewOrder(row.OrderId, row.OrderNumber, row.PropertyAddress,
                                row.FormTypeName, row.Status!.Value, row.StartedByUserId, row.StartedByName, row.SubmittedAt!.Value))
                            .ToArray();
                        return Result.Success(new ClientOrdersOverviewPage(orders, (int)statistics.TotalResults));
                    });
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }

    private static Error Denied() => RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
        "Only a Chief Lending Officer can see all of the client's orders.");
}
