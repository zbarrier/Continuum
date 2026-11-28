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
///     Reads the staff dashboard's In progress list from RavenDB's <see cref="InProgressOrdersIndex"/>, which the
///     Subscriptions Worker's <see cref="StaffDashboardProjection"/> keeps.
/// </summary>
/// <remarks>It works like the <see cref="UnassignedOrdersGrain"/>: a stateless worker keyed <c>{tenantId}|default</c>.</remarks>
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
                var names = await UserDirectoryNames.LoadAsync(GrainFactory, tenantId);

                using var session = store.OpenAsyncSession();
                var documents = await session.Query<InProgressOrdersIndex.Result, InProgressOrdersIndex>()
                    .Statistics(out QueryStatistics statistics)
                    .Where(order => order.TenantId == tenantId)
                    .OrderBy(order => order.HasNoDueDate)
                    .ThenBy(order => order.DueDate)
                    .ThenBy(order => order.OrderNumberOrMax)
                    .ThenBy(order => order.OrderId)
                    .Skip(skip)
                    .Take(take)
                    .OfType<StaffDashboardOrder>()
                    .ToListAsync();

                var orders = documents
                    .Select(order => new InProgressOrder(order.OrderId, order.OrderNumber, names.ClientName(order.ClientId),
                        order.PropertyAddress, order.AssignedToUserId!, names.UserName(order.AssignedToUserId),
                        order.Status!.Value, order.DueDate))
                    .ToArray();
                return Result.Success(new InProgressOrdersPage(orders, (int)statistics.TotalResults));
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }
}
