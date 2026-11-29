using System.Security.Claims;

using Duende.IdentityModel;

using GetRDone.Orders.Abstractions;
using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.SharedKernel;

namespace GetRDone.Orders.Grains.Tests.Data;

/// <summary>
///     The reference data of the tests: the catalogs seeded into the read models, and the organizations and users
///     <see cref="TestOrganizations"/> registers in the test cluster and projects into the user directory and fee panel.
/// </summary>
public static class TestData
{
    /// <summary>Summit Valuation, the AMC tenant the tests run in.</summary>
    public const string TenantId = "summit";

    public const string TenantName = "Summit Valuation";

    /// <summary>A tenant with no seeded data.</summary>
    public const string OtherTenantId = "other";

    /// <summary>The time of events in a Given, when the test doesn't care when they occurred.</summary>
    public static DateTimeOffset At { get; } = new(2026, 11, 17, 9, 5, 0, TimeSpan.Zero);

    /// <summary>The web app's URL, which the notifiers link to.</summary>
    public const string WebBaseUrl = "https://getrdone.test/";

    public const string LakeviewCreditUnionClientId = "summit|9b3e7d21";
    public const string LakeviewCreditUnionName = "Lakeview Credit Union";
    public const string HarborNationalBankClientId = "summit|2f6a8c14";
    public const string HarborNationalBankName = "Harbor National Bank";

    public const string RidgeAppraisalGroupVendorId = "summit|5e1c9a37";
    public const string CedarPointAppraisalsVendorId = "summit|b8d24f60";

    /// <summary>A vendor ID the test tenant never registered.</summary>
    public const string UnknownVendorId = "summit|0f7e3a91";

    public static FeePanelVendor RidgeAppraisalGroup { get; } = new(RidgeAppraisalGroupVendorId, "Ridge Appraisal Group", ["NC", "SC"]);
    public static FeePanelVendor CedarPointAppraisals { get; } = new(CedarPointAppraisalsVendorId, "Cedar Point Appraisals", ["NC"]);

    public static IntendedUse Refinance { get; } = new("summit|7a1d0c42", 2, "Refinance");
    public static IntendedUse Purchase { get; } = new("summit|3e8b5f19", 1, "Purchase");

    public static DocumentType PurchaseContract { get; } = new("summit|4a8e2c61", 2, "Purchase contract");
    public static DocumentType Survey { get; } = new("summit|c3f7b905", 1, "Survey");

    public static OrderableFormType UniformResidentialAppraisal { get; } = new("summit|d05e9b37", 1, "Uniform Residential Appraisal Report");
    public static OrderableFormType DesktopAppraisal { get; } = new("summit|8e2b6f41", 2, "Desktop Appraisal");

    public static OrderableService ResidentialAppraisal { get; } = new(
        "summit|6c4f2a90", 3, "Residential Appraisal", [UniformResidentialAppraisal, DesktopAppraisal]);

    public static OrderableFormType NarrativeAppraisal { get; } = new("summit|a2c6f8e0", 1, "Narrative Appraisal Report");
    public static OrderableFormType RestrictedAppraisal { get; } = new("summit|5d9b3c72", 2, "Restricted Appraisal Report");

    public static OrderableService CommercialAppraisal { get; } = new(
        "summit|4b7e1d03", 1, "Commercial Appraisal", [NarrativeAppraisal, RestrictedAppraisal]);

    public static UserDirectoryEntry ClientUser1 { get; } = DirectoryEntry(
        RequestedByUsers.ClientUser1, "Loan Officer", LakeviewCreditUnionName, UserRoles.ClientLoanOfficer, LakeviewCreditUnionClientId);

    public static UserDirectoryEntry ClientUser2 { get; } = DirectoryEntry(
        RequestedByUsers.ClientUser2, "Loan Officer", HarborNationalBankName, UserRoles.ClientLoanOfficer, HarborNationalBankClientId);

    /// <summary>Grace Kim, Lakeview Credit Union's Credit Approver, who is emailed to approve its descriptions of work.</summary>
    public static UserDirectoryEntry CreditApprover1 { get; } = DirectoryEntry(
        RequestedByUsers.CreditApprover1, "Credit Approver", LakeviewCreditUnionName, UserRoles.ClientCreditApprover,
        LakeviewCreditUnionClientId);

    public static UserDirectoryEntry OtherCreditApprover1 { get; } = DirectoryEntry(
        RequestedByUsers.OtherCreditApprover1, "Credit Approver", HarborNationalBankName, UserRoles.ClientCreditApprover,
        HarborNationalBankClientId);

    public static UserDirectoryEntry ChiefLendingOfficer1 { get; } = DirectoryEntry(
        RequestedByUsers.ChiefLendingOfficer1, "Chief Lending Officer", LakeviewCreditUnionName, UserRoles.ClientChiefLendingOfficer,
        LakeviewCreditUnionClientId);

    /// <summary>Tommy Jones, the test tenant's Client Services Director, who is told about new orders.</summary>
    public static UserDirectoryEntry Director1 { get; } = DirectoryEntry(
        RequestedByUsers.Director1, "Client Services Director", TenantName, UserRoles.ClientServicesDirector);

    public static UserDirectoryEntry Manager1 { get; } = DirectoryEntry(
        RequestedByUsers.Manager1, "Client Services Manager", TenantName, UserRoles.ClientServicesManager);

    public static UserDirectoryEntry Director2 { get; } = DirectoryEntry(
        RequestedByUsers.Director2, "Client Services Director", TenantName, UserRoles.ClientServicesDirector);

    public static UserDirectoryEntry Manager2 { get; } = DirectoryEntry(
        RequestedByUsers.Manager2, "Client Services Manager", TenantName, UserRoles.ClientServicesManager);

    public static UserDirectoryEntry Specialist1 { get; } = DirectoryEntry(
        RequestedByUsers.Specialist1, "Client Service Specialist", TenantName, UserRoles.ClientServiceSpecialist);

    public static UserDirectoryEntry TenantAdmin1 { get; } = DirectoryEntry(
        RequestedByUsers.TenantAdmin1, "Tenant Admin", TenantName, UserRoles.TenantAdmin);

    public static UserDirectoryEntry VendorUser1 { get; } = DirectoryEntry(
        RequestedByUsers.VendorUser1, "Certified Residential Appraiser", "Ridge Appraisal Group", UserRoles.Vendor,
        vendorId: RidgeAppraisalGroupVendorId);

    public static UserDirectoryEntry VendorUser2 { get; } = DirectoryEntry(
        RequestedByUsers.VendorUser2, "Office Manager", "Ridge Appraisal Group", UserRoles.Vendor,
        vendorId: RidgeAppraisalGroupVendorId);

    public static UserDirectoryEntry OtherVendorUser1 { get; } = DirectoryEntry(
        RequestedByUsers.OtherVendorUser1, "Certified General Appraiser", "Cedar Point Appraisals", UserRoles.Vendor,
        vendorId: CedarPointAppraisalsVendorId);

    /// <summary>The Order Number Assigner's account, a tenant user that acts for the AMC but is not one of its staff.</summary>
    public static UserDirectoryEntry OrderNumberAssigner { get; } = new(
        AutomationUser.OrderNumberAssigner.GetTenantUserId(TenantId), AutomationUser.OrderNumberAssigner.DisplayName,
        "Automation", TenantName, "order-number-assigner@summitvaluation.example", [UserRoles.Automation], null, null);

    public static IntendedUse[] IntendedUses { get; } = [Refinance, Purchase];

    public static DocumentType[] DocumentTypes { get; } = [PurchaseContract, Survey];

    public static OrderableService[] OrderableServices { get; } = [ResidentialAppraisal, CommercialAppraisal];

    public static UserDirectoryEntry[] Users { get; } =
    [
        ClientUser1, ClientUser2, CreditApprover1, OtherCreditApprover1, ChiefLendingOfficer1, Director1, Manager1, Specialist1,
        Director2, Manager2, TenantAdmin1, OrderNumberAssigner, VendorUser1, VendorUser2, OtherVendorUser1
    ];

    public static FeePanelVendor[] Vendors { get; } = [RidgeAppraisalGroup, CedarPointAppraisals];

    private static UserDirectoryEntry DirectoryEntry(
        ClaimsPrincipal user, string title, string organizationName, string role, string? clientId = null, string? vendorId = null)
        => new(user.GetTenantUserId(), user.Identity!.Name!, title, organizationName, user.FindFirstValue(JwtClaimTypes.Email)!,
            [role], clientId, vendorId);
}
