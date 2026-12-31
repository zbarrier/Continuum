using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Silo.Seeding;

/// <summary>
///     The demo's tenant, client, vendor and users, as the event model names them, which <see cref="StartupSeeder"/>
///     registers and adds when the silo starts.
/// </summary>
/// <remarks>
///     The users' IDs are the ones GetRDone.Identity gives them; keep the two in sync. <see cref="Users"/> lists each
///     user after the user they report to, the order they must be added in.
/// </remarks>
internal static class DemoSeedData
{
    public const string TenantId = "summit";
    public const string TenantName = "Summit Valuation Partners";

    public const string RiverbendBankAndTrustClientId = "summit|c8e41a7d";
    public const string RiverbendBankAndTrustName = "Riverbend Bank & Trust";

    public const string NorthstarAppraisalGroupVendorId = "summit|61a7d2c9";
    public const string NorthstarAppraisalGroupName = "Northstar Appraisal Group";
    public static readonly string[] NorthstarAppraisalGroupLicensedStates = ["VA"];

    public const string ClaireHollisUserId = "summit|10007e53-5c4c-4ebc-a08f-dd550d5ba48f";
    public const string SamReedUserId = "summit|3005c2d8-6e1f-4a7b-9c3d-5e8f1a2b4c6d";
    public const string DanaWhitfieldUserId = "summit|10479dae-c071-4fbc-b8eb-f74fcf02ffe0";
    public const string JordanPierceUserId = "summit|10426290-360c-4945-ae6b-0eeeac3ce1d4";
    public const string RobertSinclairUserId = "summit|7301fd69-bc6d-4b1a-96c9-f41b50075257";
    public const string AlexRiveraUserId = "summit|7304a1f2-3c5d-4e6f-8a9b-0c1d2e3f4a5b";
    public const string TaylorBrooksUserId = "summit|7305084f-fa8c-40b6-94e6-b217bd7cd32f";
    public const string MarkNolanUserId = "summit|5701c3e9-2a4b-4c6d-8e0f-1a2b3c4d5e6f";

    public static IReadOnlyList<DemoUser> Users { get; } =
    [
        Staff(ClaireHollisUserId, "Claire Hollis", "Tenant Admin", "claire.hollis@summitvaluation.example", UserRoles.TenantAdmin, null),
        Staff(SamReedUserId, "Sam Reed", "Client Services Director", "sam.reed@summitvaluation.example",
            UserRoles.ClientServicesDirector, ClaireHollisUserId),
        Staff(DanaWhitfieldUserId, "Dana Whitfield", "Client Services Manager", "dwhitfield@summitvaluation.example",
            UserRoles.ClientServicesManager, SamReedUserId),
        Staff(JordanPierceUserId, "Jordan Pierce", "Client Service Specialist", "jpierce@summitvaluation.example",
            UserRoles.ClientServiceSpecialist, DanaWhitfieldUserId),
        Automation(AutomationUser.SeedScript, "seed-script@summitvaluation.example"),
        Automation(AutomationUser.OrderNumberAssigner, "order-number-assigner@summitvaluation.example"),
        Automation(AutomationUser.NewOrderNotifier, "new-order-notifier@summitvaluation.example"),
        Automation(AutomationUser.DocumentRequestNotifier, "document-request-notifier@summitvaluation.example"),
        Automation(AutomationUser.DescriptionOfWorkApprovalNotifier, "dow-approval-notifier@summitvaluation.example"),
        Automation(AutomationUser.DescriptionOfWorkApprovedNotifier, "dow-approved-notifier@summitvaluation.example"),
        Automation(AutomationUser.VendorAssignmentNotifier, "vendor-assignment-notifier@summitvaluation.example"),
        Automation(AutomationUser.ReportDeliveredNotifier, "report-delivered-notifier@summitvaluation.example"),
        Automation(AutomationUser.OrderShippedNotifier, "order-shipped-notifier@summitvaluation.example"),
        ClientUser(RobertSinclairUserId, "Robert Sinclair", "Chief Lending Officer", "robert.sinclair@riverbendbank.example",
            UserRoles.ClientChiefLendingOfficer, null),
        ClientUser(AlexRiveraUserId, "Alex Rivera", "Loan Officer", "alex.rivera@riverbendbank.example", UserRoles.ClientLoanOfficer,
            RobertSinclairUserId),
        ClientUser(TaylorBrooksUserId, "Taylor Brooks", "Credit Approver", "tbrooks@riverbendbank.example", UserRoles.ClientCreditApprover,
            RobertSinclairUserId),
        new(MarkNolanUserId, OrganizationKind.Vendor, NorthstarAppraisalGroupVendorId, "Mark Nolan", "Owner, Certified General Appraiser",
            "mark@northstarappraisal.example", [UserRoles.Vendor], null)
    ];

    private static DemoUser Staff(string userId, string displayName, string title, string email, string role, string? reportsToUserId)
        => new(userId, OrganizationKind.Tenant, TenantId, displayName, title, email, [role], reportsToUserId);

    private static DemoUser Automation(AutomationUser account, string email)
        => new(account.GetTenantUserId(TenantId), OrganizationKind.Tenant, TenantId, account.DisplayName, "Automation", email,
            [AutomationUser.Role], null);

    private static DemoUser ClientUser(
        string userId, string displayName, string title, string email, string role, string? reportsToUserId)
        => new(userId, OrganizationKind.Client, RiverbendBankAndTrustClientId, displayName, title, email, [role], reportsToUserId);
}

/// <summary>A user <see cref="StartupSeeder"/> adds to the organization of <paramref name="Kind"/>.</summary>
internal sealed record DemoUser(
    string UserId,
    OrganizationKind Kind,
    string OrganizationId,
    string DisplayName,
    string Title,
    string Email,
    string[] Roles,
    string? ReportsToUserId);
