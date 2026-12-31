using System.Security.Claims;

using Duende.IdentityModel;

using GetRDone.SharedKernel;

namespace GetRDone.Orders.Grains.Tests.Data;

/// <summary>The signed-in users that make requests in the tests, with the claims GetRDone.Identity issues.</summary>
public static class RequestedByUsers
{
    /// <summary>The claim GetRDone.Identity uses for the user's tenant.</summary>
    public const string TenantIdClaim = "tenant_id";

    /// <summary>John Doe, a Loan Officer of Lakeview Credit Union, who starts orders.</summary>
    public static ClaimsPrincipal ClientUser1 { get; } = CreateUser(
        "356fb80c-690a-48de-a9fd-0403a71ebd44", "johnDoe", "John", "Doe", "john.doe@lakeviewcu.example", UserRoles.ClientLoanOfficer);

    /// <summary>Jane Doe, a Loan Officer of Harbor National Bank.</summary>
    public static ClaimsPrincipal ClientUser2 { get; } = CreateUser(
        "a89ce62a-ac8c-4023-bd49-19f3ef25bdb8", "janeDoe", "Jane", "Doe", "jane.doe@harbornational.example", UserRoles.ClientLoanOfficer);

    /// <summary>Grace Kim, the Credit Approver of Lakeview Credit Union, who approves the descriptions of work of its orders.</summary>
    public static ClaimsPrincipal CreditApprover1 { get; } = CreateUser(
        "8c2e4a6f-1d3b-4f5e-9a7c-0b2d4f6e8a13", "graceKim", "Grace", "Kim", "grace.kim@lakeviewcu.example",
        UserRoles.ClientCreditApprover);

    /// <summary>Morgan Hale, the Credit Approver of Harbor National Bank, another client.</summary>
    public static ClaimsPrincipal OtherCreditApprover1 { get; } = CreateUser(
        "3f5a7c9e-2b4d-4e6f-8a0c-1d3e5f7a9b25", "morganHale", "Morgan", "Hale", "morgan.hale@harbornational.example",
        UserRoles.ClientCreditApprover);

    /// <summary>
    ///     Diane Carter, the Chief Lending Officer of Lakeview Credit Union, who may view its orders but not enter or act on
    ///     them.
    /// </summary>
    public static ClaimsPrincipal ChiefLendingOfficer1 { get; } = CreateUser(
        "6b8d0f2a-4c6e-4a8b-9d1f-3e5a7c9b1d47", "dianeCarter", "Diane", "Carter", "diane.carter@lakeviewcu.example",
        UserRoles.ClientChiefLendingOfficer);

    /// <summary>Tommy Jones, the AMC's Client Services Director, who is not a client user and assigns orders.</summary>
    public static ClaimsPrincipal Director1 { get; } = CreateUser(
        "49a9d592-00b0-43a9-acb2-5da7f8fcee2e", "tommyJones", "Tommy", "Jones", "tommy.jones@summitvaluation.example",
        UserRoles.ClientServicesDirector);

    /// <summary>Priya Shah, the AMC's Client Services Manager, who assigns orders like the Client Services Director.</summary>
    public static ClaimsPrincipal Manager1 { get; } = CreateUser(
        "d3a7c1e5-8b2f-4d6a-9c0e-5f1b3d7a9c26", "priyaShah", "Priya", "Shah", "priya.shah@summitvaluation.example",
        UserRoles.ClientServicesManager);

    /// <summary>
    ///     Riley Chen, the AMC's other Client Services Director, ranked the same as Tommy Jones. The ID sorts after his so he
    ///     stays the first Director in the user directory, who is told about new orders.
    /// </summary>
    public static ClaimsPrincipal Director2 { get; } = CreateUser(
        "f1c3e5a7-9b2d-4f6a-8c0e-3d5b7f9a1c62", "rileyChen", "Riley", "Chen", "riley.chen@summitvaluation.example",
        UserRoles.ClientServicesDirector);

    /// <summary>Morgan Ellis, the AMC's other Client Services Manager, ranked the same as Priya Shah.</summary>
    public static ClaimsPrincipal Manager2 { get; } = CreateUser(
        "5e7a9c1b-3d5f-4b8a-a2c4-6e8f0b2d4a97", "morganEllis", "Morgan", "Ellis", "morgan.ellis@summitvaluation.example",
        UserRoles.ClientServicesManager);

    /// <summary>Maria Lopez, an AMC Client Service Specialist, who works on the orders assigned to her but can't assign them.</summary>
    public static ClaimsPrincipal Specialist1 { get; } = CreateUser(
        "b6d1e8f3-2a4c-4e7b-9d05-7c3a1f9e2b48", "mariaLopez", "Maria", "Lopez", "maria.lopez@summitvaluation.example",
        UserRoles.ClientServiceSpecialist);

    /// <summary>Sam Patel, the AMC's tenant admin, who can do anything the Client Services Director can.</summary>
    public static ClaimsPrincipal TenantAdmin1 { get; } = CreateUser(
        "e2f4a6c8-1b3d-4f5a-8c7e-9d0b2a4c6e81", "samPatel", "Sam", "Patel", "sam.patel@summitvaluation.example",
        UserRoles.TenantAdmin);

    /// <summary>Ryan Brooks, a user of Ridge Appraisal Group, a vendor of the AMC.</summary>
    public static ClaimsPrincipal VendorUser1 { get; } = CreateUser(
        "c4e8a2f6-3b5d-4a7c-9e1f-2d6b8a0c4e93", "ryanBrooks", "Ryan", "Brooks", "ryan.brooks@ridgeappraisal.example", UserRoles.Vendor);

    /// <summary>Lena Brooks, another user of Ridge Appraisal Group.</summary>
    public static ClaimsPrincipal VendorUser2 { get; } = CreateUser(
        "7f1b3d5a-9c2e-4b6d-8a0f-1e3c5a7b9d24", "lenaBrooks", "Lena", "Brooks", "lena.brooks@ridgeappraisal.example", UserRoles.Vendor);

    /// <summary>Owen Hart, a user of Cedar Point Appraisals, another vendor of the AMC.</summary>
    public static ClaimsPrincipal OtherVendorUser1 { get; } = CreateUser(
        "2a6c8e0b-4d1f-4c3a-b5e7-9f0a2c4e6b18", "owenHart", "Owen", "Hart", "owen.hart@cedarpoint.example", UserRoles.Vendor);

    /// <summary>
    ///     A Loan Officer with a new ID, for tests of per-user read models that must start empty even though the test cluster
    ///     is shared.
    /// </summary>
    public static ClaimsPrincipal NewClientUser() => CreateUser(
        Guid.NewGuid().ToString(), "newClient", "New", "Client", "new.client@lakeviewcu.example", UserRoles.ClientLoanOfficer);

    /// <summary>
    ///     Copies <paramref name="user"/> as a user of <paramref name="tenantId"/>, for tests of another tenant's grains, which
    ///     only its own users can call.
    /// </summary>
    public static ClaimsPrincipal InTenant(ClaimsPrincipal user, string tenantId)
    {
        var identity = (ClaimsIdentity)user.Identity!;
        return new ClaimsPrincipal(new ClaimsIdentity(
            identity.Claims.Where(claim => claim.Type != TenantIdClaim).Append(new Claim(TenantIdClaim, tenantId)),
            identity.AuthenticationType, identity.NameClaimType, identity.RoleClaimType));
    }

    private static ClaimsPrincipal CreateUser(
        string subject, string userName, string givenName, string familyName, string email, string role)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(JwtClaimTypes.Subject, subject),
            new Claim(JwtClaimTypes.PreferredUserName, userName),
            new Claim(JwtClaimTypes.Name, $"{givenName} {familyName}"),
            new Claim(JwtClaimTypes.GivenName, givenName),
            new Claim(JwtClaimTypes.FamilyName, familyName),
            new Claim(JwtClaimTypes.Email, email),
            new Claim(JwtClaimTypes.Role, role),
            new Claim(TenantIdClaim, TestData.TenantId)
        ], "TestAuthentication", JwtClaimTypes.Name, JwtClaimTypes.Role));
    }
}
