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
}
