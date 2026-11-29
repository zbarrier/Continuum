using GetRDone.SharedKernel;

namespace GetRDone.Orders.Abstractions;

/// <summary>
///     Which of the <see cref="UserRoles"/> are a client's users. The grains check the roles themselves to decide who may start
///     and approve orders, and the web app this group to decide what to show.
/// </summary>
public static class ClientRoles
{
    /// <summary>Every client role, comma-separated for <c>[Authorize(Roles = ...)]</c>.</summary>
    public const string AnyClient = UserRoles.ClientLoanOfficer + "," + UserRoles.ClientCreditApprover + ","
        + UserRoles.ClientChiefLendingOfficer;

    /// <summary>Every client role: the Loan Officer, the Credit Approver and the Chief Lending Officer.</summary>
    public static IReadOnlyList<string> Client { get; } =
        [UserRoles.ClientLoanOfficer, UserRoles.ClientCreditApprover, UserRoles.ClientChiefLendingOfficer];
}
