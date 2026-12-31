namespace GetRDone.Orders.Projections.RavenDB.FeePanel;

/// <summary>
///     A vendor on the tenant's fee panel, which the AMC assigns orders to, with the states it is licensed to appraise in
///     (see <see cref="FeePanelProjection"/>).
/// </summary>
public sealed class FeePanelMember
{
    /// <summary>The document ID, <c>FeePanelMembers/{vendorId}</c>, so a tenant's vendors share the prefix <see cref="TenantPrefix"/>.</summary>
    public string Id { get; set; } = "";

    public string TenantId { get; set; } = "";

    /// <summary>The vendor, as a tenant-qualified vendor ID.</summary>
    public string VendorId { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>The two-letter postal abbreviations of the states the vendor is licensed in.</summary>
    public string[] LicensedStates { get; set; } = [];

    /// <summary>The document ID of a vendor's document.</summary>
    public static string IdFor(string vendorId) => $"FeePanelMembers/{vendorId}";

    /// <summary>The prefix of the document IDs of a tenant's vendors; the <c>|</c> keeps one tenant's ID from matching another's.</summary>
    public static string TenantPrefix(string tenantId) => $"FeePanelMembers/{tenantId}|";
}
