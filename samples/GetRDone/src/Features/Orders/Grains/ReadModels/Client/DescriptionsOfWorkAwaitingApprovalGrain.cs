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
///     Reads the DescriptionsOfWorkAwaitingApproval list from RavenDB's <see cref="DescriptionsOfWorkAwaitingApprovalIndex"/>,
///     which the Subscriptions Worker's <see cref="ClientDashboardProjection"/> keeps, returning only the signed-in Credit
///     Approver's client's descriptions of work.
/// </summary>
/// <remarks>It works like the <see cref="VendorOrdersGrain"/>: a stateless worker keyed <c>{tenantId}|default</c>.</remarks>
[StatelessWorker]
[GrainType("descriptionsOfWorkAwaitingApproval")]
[Authorize]
public sealed class DescriptionsOfWorkAwaitingApprovalGrain(
    IDocumentStore store,
    ILogger<DescriptionsOfWorkAwaitingApprovalGrain> logger)
    : Grain, IDescriptionsOfWorkAwaitingApprovalGrain
{
    public async Task<Result<DescriptionsOfWorkAwaitingApprovalPage>> GetDescriptionsOfWorkAsync(int skip, int take)
    {
        return await ReadModelPages.EnsureValidPage(skip, take)
            .BindTry(async () =>
            {
                TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);

                return await (await this.GetCurrentClientUserAsync(GrainFactory, tenantId, Denied))
                    .Ensure(user => user.Roles.Contains(UserRoles.ClientCreditApprover), _ => Denied())
                    .Bind(async user =>
                    {
                        var clientId = user.OrganizationId;
                        using var session = store.OpenAsyncSession();
                        var documents = await session.Query<ClientDashboardOrder, DescriptionsOfWorkAwaitingApprovalIndex>()
                            .Statistics(out QueryStatistics statistics)
                            .Where(order => order.TenantId == tenantId && order.ClientId == clientId)
                            .OrderBy(order => order.DescriptionOfWorkSubmittedAt)
                            .ThenBy(order => order.OrderId)
                            .Skip(skip)
                            .Take(take)
                            .ToListAsync();

                        var descriptionsOfWork = documents
                            .Select(order => new DescriptionOfWorkAwaitingApproval(order.OrderId, order.OrderNumber,
                                order.PropertyAddress, order.FormTypeName, order.DescriptionOfWorkId!,
                                order.DescriptionOfWorkVersion!.Value, order.DescriptionOfWorkSubmittedAt!.Value))
                            .ToArray();
                        return Result.Success(new DescriptionsOfWorkAwaitingApprovalPage(
                            descriptionsOfWork, (int)statistics.TotalResults));
                    });
            }, ex => GlobalGrainErrorHandler.Default(ex, logger));
    }

    private static Error Denied() => RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
        "Only a Credit Approver can see the client's descriptions of work awaiting approval.");
}
