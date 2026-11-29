namespace GetRDone.Identity.Data;

/// <summary>
///     The roles GetRDone.Identity issues in the <c>role</c> claim. They are the same as GetRDone.SharedKernel's
///     <c>UserRoles</c>, which the grains and the web app check; keep them in sync. (Identity doesn't reference the shared
///     kernel, which brings in Orleans.)
/// </summary>
public static class GetRDoneRoles
{
    /// <summary>The tenant's administrator, who manages its organizations and users and may do anything staff may.</summary>
    public const string TenantAdmin = "tenant-admin";

    /// <summary>The Client Services Director, who assigns new orders.</summary>
    public const string ClientServicesDirector = "amc-client-services-director";

    /// <summary>The Client Services Manager, who may assign orders like the Client Services Director.</summary>
    public const string ClientServicesManager = "amc-client-services-manager";

    /// <summary>The Client Service Specialist, who works on the orders assigned to them.</summary>
    public const string ClientServiceSpecialist = "amc-client-service-specialist";

    /// <summary>A user of one of the AMC's clients, who orders appraisals.</summary>
    public const string Client = "client";

    /// <summary>A user of one of the AMC's vendors, who fulfills the orders assigned to the vendor.</summary>
    public const string Vendor = "vendor";

    /// <summary>The service accounts the automations and the startup seeder run as; nobody signs in with them.</summary>
    public const string Automation = "automation";

    public static IReadOnlyList<string> All { get; } =
        [TenantAdmin, ClientServicesDirector, ClientServicesManager, ClientServiceSpecialist, Client, Vendor, Automation];
}
