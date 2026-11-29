using System.Net;

using Continuum.CSharpFunctionalExtensions;
using Continuum.CSharpFunctionalExtensions.Orleans;
using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Projections.RavenDB.ClientDashboard;
using GetRDone.SharedKernel;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

using Orleans.Concurrency;

using Raven.Client.Documents;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>
///     Reads the ApprovedDescriptionsOfWork list from RavenDB's <see cref="ApprovedDescriptionsOfWorkIndex"/>, which the
///     Subscriptions Worker's <see cref="ClientDashboardProjection"/> keeps, returning only the descriptions of work the
///     signed-in Credit Approver approved.
/// </summary>
/// <remarks>It works like the <see cref="VendorOrdersGrain"/>: a stateless worker keyed <c>{tenantId}|default</c>.</remarks>
[StatelessWorker]
[GrainType("approvedDescriptionsOfWork")]
[Authorize]
public sealed class ApprovedDescriptionsOfWorkGrain(
    IDocumentStore store,
    ILogger<ApprovedDescriptionsOfWorkGrain> logger)
    : Grain, IApprovedDescriptionsOfWorkGrain
{
    public async Task<Result<ApprovedDescriptionsOfWorkPage>> GetDescriptionsOfWorkAsync(int skip, int take)
    {
        return await ReadModelPages.EnsureValidPage(skip, take)
            .BindTry(async () =>
            {
                TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);

                return await (await this.GetCurrentClientUserAsync(GrainFactory, tenantId, Denied))
                    .Ensure(user => user.Roles.Contains(UserRoles.ClientCreditApprover), _ => Denied())
                    .Bind(async user =>
                    {
                        var approverUserId = user.UserId;
                        using var session = store.OpenAsyncSession();
                        var documents = await session.Query<ClientDashboardOrder, ApprovedDescriptionsOfWorkIndex>()
                            .Statistics(out QueryStatistics statistics)
                            .Where(order => order.TenantId == tenantId && order.DescriptionOfWorkApprovedByUserId == approverUserId)
                            .OrderByDescending(order => order.DescriptionOfWorkApprovedAt)
                            .ThenBy(order => order.OrderId)
                            .Skip(skip)
                            .Take(take)
                            .ToListAsync();

                        var descriptionsOfWork = documents
                            .Select(order => new ApprovedDescriptionOfWork(order.OrderId, order.OrderNumber,
                                order.PropertyAddress, order.FormTypeName, order.ApprovedDescriptionOfWorkVersion!.Value,
                                order.DescriptionOfWorkApprovedAt!.Value, order.Status!.Value))
                            .ToArray();
                        return Result.Success(new ApprovedDescriptionsOfWorkPage(
                            descriptionsOfWork, (int)statistics.TotalResults));
                    });
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }

    private static Error Denied() => RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
        "Only a Credit Approver can see the descriptions of work they approved.");
}
