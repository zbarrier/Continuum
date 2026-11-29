using Continuum.CSharpFunctionalExtensions;

using Orleans.Concurrency;

namespace GetRDone.Orders.Abstractions.ReadModels;

/// <summary>
///     A client's orders whose description of work waits for approval (the DescriptionsOfWorkAwaitingApproval read model),
///     waiting longest first; what the client's Credit Approvers see. An order leaves the list when its description of work
///     is approved. Each tenant has one instance, keyed <c>{tenantId}|default</c>, and a Credit Approver sees only the
///     orders of their own client.
/// </summary>
public interface IDescriptionsOfWorkAwaitingApprovalGrain : IGrainWithStringKey
{
    /// <summary>
    ///     Gets up to <paramref name="take"/> of the signed-in Credit Approver's client's descriptions of work awaiting
    ///     approval after skipping <paramref name="skip"/>, with the total count.
    /// </summary>
    [ReadOnly]
    Task<Result<DescriptionsOfWorkAwaitingApprovalPage>> GetDescriptionsOfWorkAsync(int skip, int take);
}

/// <summary>An order whose description of work waits for the client's approval.</summary>
/// <param name="OrderId">The order.</param>
/// <param name="OrderNumber">The order number, or null until the order number assigner gives the order its number.</param>
/// <param name="PropertyAddress">The property address on one line.</param>
/// <param name="FormTypeName">The form type ordered.</param>
/// <param name="DescriptionOfWorkId">The description of work.</param>
/// <param name="DescriptionOfWorkVersion">The version waiting for approval.</param>
/// <param name="SubmittedAt">When that version was submitted.</param>
[GenerateSerializer, Immutable]
public sealed record DescriptionOfWorkAwaitingApproval(
    string OrderId,
    long? OrderNumber,
    string PropertyAddress,
    string FormTypeName,
    string DescriptionOfWorkId,
    int DescriptionOfWorkVersion,
    DateTimeOffset SubmittedAt);

/// <summary>A page of <see cref="DescriptionOfWorkAwaitingApproval"/>s.</summary>
/// <param name="DescriptionsOfWork">The descriptions of work on the page.</param>
/// <param name="TotalCount">The number of descriptions of work on all pages.</param>
[GenerateSerializer, Immutable]
public sealed record DescriptionsOfWorkAwaitingApprovalPage(
    DescriptionOfWorkAwaitingApproval[] DescriptionsOfWork,
    int TotalCount);
