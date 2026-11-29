namespace GetRDone.Orders.Projections.RavenDB.UserDirectory;

/// <summary>
///     The tenant, a client or a vendor, by name (see <see cref="UserDirectoryProjection"/>). The projection copies the
///     name onto the organization's users.
/// </summary>
public sealed class UserDirectoryOrganization
{
    /// <summary>The document ID, <c>UserDirectoryOrganizations/{organizationId}</c>.</summary>
    public string Id { get; set; } = "";

    /// <summary>The tenant ID of the tenant, or the client or vendor ID of a client or vendor.</summary>
    public string OrganizationId { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>The document ID of an organization's document.</summary>
    public static string IdFor(string organizationId) => $"UserDirectoryOrganizations/{organizationId}";
}
