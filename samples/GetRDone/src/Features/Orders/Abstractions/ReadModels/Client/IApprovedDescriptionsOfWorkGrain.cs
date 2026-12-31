using Continuum.CSharpFunctionalExtensions;

using Orleans.Concurrency;

namespace GetRDone.Orders.Abstractions.ReadModels;

/// <summary>
///     The orders whose description of work a Credit Approver approved (the ApprovedDescriptionsOfWork read model), most
///     recently approved first, with each order's status now. An order joins the signed-in Credit Approver's list when they
///     approve its description of work, the same moment it leaves the descriptions of work awaiting approval. Each tenant has
///     one instance, keyed <c>{tenantId}|default</c>, and a Credit Approver sees only their own approvals.
/// </summary>
public interface IApprovedDescriptionsOfWorkGrain : IGrainWithStringKey
{
    /// <summary>
    ///     Gets up to <paramref name="take"/> of the descriptions of work the signed-in Credit Approver approved after skipping
    ///     <paramref name="skip"/>, with the total count.
    /// </summary>
    [ReadOnly]
    Task<Result<ApprovedDescriptionsOfWorkPage>> GetDescriptionsOfWorkAsync(int skip, int take);
}

/// <summary>An order whose description of work the Credit Approver approved.</summary>
/// <param name="OrderId">The order.</param>
/// <param name="OrderNumber">The order number, or null until the order number assigner gives the order its number.</param>
/// <param name="PropertyAddress">The property address on one line.</param>
/// <param name="FormTypeName">The form type ordered.</param>
/// <param name="DescriptionOfWorkVersion">The version they approved.</param>
/// <param name="ApprovedAt">When they approved it.</param>
/// <param name="Status">The order's status now, as the client sees it.</param>
[GenerateSerializer, Immutable]
public sealed record ApprovedDescriptionOfWork(
    string OrderId,
    long? OrderNumber,
    string PropertyAddress,
    string FormTypeName,
    int DescriptionOfWorkVersion,
    DateTimeOffset ApprovedAt,
    ClientOrderStatus Status);

/// <summary>A page of <see cref="ApprovedDescriptionOfWork"/>s.</summary>
/// <param name="DescriptionsOfWork">The descriptions of work on the page.</param>
/// <param name="TotalCount">The number of descriptions of work on all pages.</param>
[GenerateSerializer, Immutable]
public sealed record ApprovedDescriptionsOfWorkPage(
    ApprovedDescriptionOfWork[] DescriptionsOfWork,
    int TotalCount);
