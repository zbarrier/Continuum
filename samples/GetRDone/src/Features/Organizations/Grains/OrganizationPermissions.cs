using System.Net;
using System.Security.Claims;

using Continuum.CSharpFunctionalExtensions;

using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains;

internal static class OrganizationPermissions
{
    private static readonly string[] OrganizationManagers = [UserRoles.TenantAdmin];

    /// <summary>
    ///     Only the tenant admin and the Seed Script, which registers the demo's organizations and users when the silo
    ///     starts, may register organizations and add users.
    /// </summary>
    public static Result CanManageOrganizations(ClaimsPrincipal user, UserId userId)
        => user.IsInAnyRole(OrganizationManagers) || IsSeedScript(userId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the tenant admin or the Seed Script can register organizations and add users."));

    private static bool IsSeedScript(UserId userId)
        => userId.TenantId is { } tenantId && (string)userId == AutomationUser.SeedScript.GetTenantUserId(tenantId);
}
