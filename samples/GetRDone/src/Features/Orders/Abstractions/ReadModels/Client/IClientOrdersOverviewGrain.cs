using Continuum.CSharpFunctionalExtensions;

using Orleans.Concurrency;

namespace GetRDone.Orders.Abstractions.ReadModels;

/// <summary>
///     All of a client's submitted orders (the ClientOrdersOverview read model), most recently submitted first, with who
///     started each; what the client's Chief Lending Officer sees, read-only. Each tenant has one instance, keyed
///     <c>{tenantId}|default</c>, and a Chief Lending Officer sees only the orders of their own client.
/// </summary>
public interface IClientOrdersOverviewGrain : IGrainWithStringKey
{
    /// <summary>
    ///     Gets up to <paramref name="take"/> of the signed-in Chief Lending Officer's client's orders after skipping
    ///     <paramref name="skip"/>, with the total count.
    /// </summary>
    [ReadOnly]
    Task<Result<ClientOrdersOverviewPage>> GetOrdersAsync(int skip, int take);
}

/// <summary>An order on the client's orders overview.</summary>
/// <param name="OrderId">The order.</param>
/// <param name="OrderNumber">The order number, or null until the order number assigner gives the order its number.</param>
/// <param name="PropertyAddress">The property address on one line.</param>
/// <param name="FormTypeName">The form type ordered.</param>
/// <param name="Status">The order's status as the client sees it.</param>
/// <param name="StartedByUserId">The Loan Officer who started the order, as a tenant user ID.</param>
/// <param name="StartedByName">Their name, or null when the user directory doesn't have it yet.</param>
/// <param name="SubmittedAt">When the order was submitted.</param>
[GenerateSerializer, Immutable]
public sealed record ClientOverviewOrder(
    string OrderId,
    long? OrderNumber,
    string PropertyAddress,
    string FormTypeName,
    ClientOrderStatus Status,
    string StartedByUserId,
    string? StartedByName,
    DateTimeOffset SubmittedAt);

/// <summary>A page of <see cref="ClientOverviewOrder"/>s.</summary>
/// <param name="Orders">The orders on the page.</param>
/// <param name="TotalCount">The number of orders on all pages.</param>
[GenerateSerializer, Immutable]
public sealed record ClientOrdersOverviewPage(
    ClientOverviewOrder[] Orders,
    int TotalCount);
