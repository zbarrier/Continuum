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

    /// <summary>
    ///     The prefix of every organization's document ID, followed by the organization's ID. Queries that load a client's
    ///     name by the client ID they store, such as the staff dashboard's, prepend it.
    /// </summary>
    public const string IdPrefix = "UserDirectoryOrganizations/";

    /// <summary>The document ID of an organization's document.</summary>
    public static string IdFor(string organizationId) => IdPrefix + organizationId;
}
