using GetRDone.SharedKernel;

namespace GetRDone.Orders.Abstractions;

/// <summary>
///     Which of the <see cref="UserRoles"/> are the AMC's staff and which of them may assign orders. The grains check them to
///     decide who may work on orders, and the web app to decide what to show.
/// </summary>
public static class StaffRoles
{
    /// <summary>Every staff role, comma-separated for <c>[Authorize(Roles = ...)]</c>.</summary>
    public const string AnyStaff = UserRoles.TenantAdmin + "," + UserRoles.ClientServicesDirector + ","
        + UserRoles.ClientServicesManager + "," + UserRoles.ClientServiceSpecialist;

    /// <summary>Every staff role, who may see the staff dashboard and the order pages.</summary>
    public static IReadOnlyList<string> Staff { get; } =
        [UserRoles.TenantAdmin, UserRoles.ClientServicesDirector, UserRoles.ClientServicesManager, UserRoles.ClientServiceSpecialist];

    /// <summary>
    ///     The roles that may assign orders and work on any order: the Tenant Admin, the Client Services Director and the Client
    ///     Services Manager. A Client Service Specialist works only on the orders assigned to them.
    /// </summary>
    public static IReadOnlyList<string> OrderAssigners { get; } =
        [UserRoles.TenantAdmin, UserRoles.ClientServicesDirector, UserRoles.ClientServicesManager];

    /// <summary>
    ///     The staff rank of a user with <paramref name="roles"/>, from their highest staff role: the Tenant Admin, then the
    ///     Client Services Director, the Client Services Manager and the Client Service Specialist; 0 for anyone else.
    /// </summary>
    public static int Rank(IEnumerable<string> roles) => roles
        .Select(role => role switch
        {
            UserRoles.TenantAdmin => 4,
            UserRoles.ClientServicesDirector => 3,
            UserRoles.ClientServicesManager => 2,
            UserRoles.ClientServiceSpecialist => 1,
            _ => 0
        })
        .DefaultIfEmpty(0)
        .Max();

    /// <summary>
    ///     Whether the assigner may assign an order to the assignee: an order assigner may assign it to themselves or to staff
    ///     ranked below them (a Director to a Manager or a Specialist, a Manager to a Specialist), and the Tenant Admin to any
    ///     staff. Whether the assignee is staff at all is checked separately.
    /// </summary>
    public static bool MayAssignTo(
        string assignerId, IReadOnlyCollection<string> assignerRoles, string assigneeId, IReadOnlyCollection<string> assigneeRoles)
        => assignerRoles.Any(OrderAssigners.Contains)
            && (assigneeId == assignerId
                || assignerRoles.Contains(UserRoles.TenantAdmin)
                || Rank(assigneeRoles) < Rank(assignerRoles));
}
