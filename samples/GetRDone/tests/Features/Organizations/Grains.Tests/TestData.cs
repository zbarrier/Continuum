using System.Security.Claims;

using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.SharedKernel;

using ManagedCode.Orleans.Identity.Core.Constants;

namespace GetRDone.Organizations.Grains.Tests;

/// <summary>
///     The organizations and users the tests set up. Each test class instance works in its own <see cref="TenantId"/>, so
///     the tests share a cluster without seeing each other's grains.
/// </summary>
public sealed class TestData
{
    public const string TenantName = "Summit Valuation Partners";
    public const string ClientName = "Riverbend Bank & Trust";
    public const string VendorName = "Northstar Appraisal Group";

    public TestData()
    {
        TenantId = "t" + Guid.NewGuid().ToString("N");
        TenantGrainId = TenantKey.Create(TenantId, TenantGrainFactoryExtensions.DefaultKey);
        ClientId = TenantKey.Create(TenantId, "c8e41a7d");
        OtherClientId = TenantKey.Create(TenantId, "d81e4f20");
        VendorId = TenantKey.Create(TenantId, "61a7d2c9");
        SeedScriptUserId = AutomationUser.SeedScript.GetTenantUserId(TenantId);
    }

    public string TenantId { get; }
    public string TenantGrainId { get; }
    public string ClientId { get; }
    public string OtherClientId { get; }
    public string VendorId { get; }
    public string SeedScriptUserId { get; }

    public string NewUserId() => TenantKey.Create(TenantId, Guid.NewGuid().ToString());

    public void SignInAsSeedScript() => SignIn(AutomationUser.SeedScript.CreatePrincipal(TenantId));

    /// <summary>Signs in a user of the tenant with <paramref name="role"/>.</summary>
    /// <returns>The user's tenant-qualified ID.</returns>
    public string SignInAs(string role)
    {
        var userGuid = Guid.NewGuid().ToString();
        SignIn(new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", userGuid),
            new Claim("name", "Test User"),
            new Claim("role", role),
            new Claim("tenant_id", TenantId)
        ], "Test", "name", "role")));
        return TenantKey.Create(TenantId, userGuid);
    }

    public static void SignOut() => RequestContext.Remove(OrleansIdentityConstants.USER_CLAIMS);

    public TenantRegistered TenantRegistered() => new()
    {
        TenantId = TenantId,
        Name = TenantName,
        InitiatedBy = SeedScriptUserId,
        OccurredAt = DateTimeOffset.UtcNow
    };

    public ClientRegistered ClientRegistered(string? clientId = null) => new()
    {
        ClientId = clientId ?? ClientId,
        Name = ClientName,
        InitiatedBy = SeedScriptUserId,
        OccurredAt = DateTimeOffset.UtcNow
    };

    public VendorRegistered VendorRegistered() => new()
    {
        VendorId = VendorId,
        Name = VendorName,
        LicensedStates = ["VA"],
        InitiatedBy = SeedScriptUserId,
        OccurredAt = DateTimeOffset.UtcNow
    };

    public TenantUserAdded TenantUserAdded(string userId, string? reportsToUserId = null) => new()
    {
        UserId = userId,
        TenantId = TenantId,
        DisplayName = "Claire Hollis",
        Title = "Tenant Admin",
        Email = "claire.hollis@summitvaluation.example",
        Roles = [UserRoles.TenantAdmin],
        ReportsToUserId = reportsToUserId,
        InitiatedBy = SeedScriptUserId,
        OccurredAt = DateTimeOffset.UtcNow
    };

    public ClientUserAdded ClientUserAdded(string userId, string? clientId = null, string? reportsToUserId = null) => new()
    {
        UserId = userId,
        ClientId = clientId ?? ClientId,
        DisplayName = "Robert Sinclair",
        Title = "Chief Lending Officer",
        Email = "robert.sinclair@riverbendbank.example",
        Roles = [UserRoles.ClientChiefLendingOfficer],
        ReportsToUserId = reportsToUserId,
        InitiatedBy = SeedScriptUserId,
        OccurredAt = DateTimeOffset.UtcNow
    };

    public VendorUserAdded VendorUserAdded(string userId, string? reportsToUserId = null) => new()
    {
        UserId = userId,
        VendorId = VendorId,
        DisplayName = "Mark Nolan",
        Title = "Owner, Certified General Appraiser",
        Email = "mark@northstarappraisal.example",
        Roles = [UserRoles.Vendor],
        ReportsToUserId = reportsToUserId,
        InitiatedBy = SeedScriptUserId,
        OccurredAt = DateTimeOffset.UtcNow
    };

    private static void SignIn(ClaimsPrincipal user) => RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, user);
}
