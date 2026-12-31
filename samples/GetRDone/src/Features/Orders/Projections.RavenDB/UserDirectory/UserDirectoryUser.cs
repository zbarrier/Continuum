namespace GetRDone.Orders.Projections.RavenDB.UserDirectory;

/// <summary>
///     A user of the tenant, one of its clients or one of its vendors, as the user directory shows them (see
///     <see cref="UserDirectoryProjection"/>). A client user has a <see cref="ClientId"/>, a vendor user a
///     <see cref="VendorId"/>, and the tenant's own users neither.
/// </summary>
public sealed class UserDirectoryUser
{
    /// <summary>The document ID, <c>UserDirectoryUsers/{userId}</c>, so a tenant's users share the prefix <see cref="TenantPrefix"/>.</summary>
    public string Id { get; set; } = "";

    public string TenantId { get; set; } = "";

    /// <summary>The user's ID, <c>{TenantId}|{UserGuid}</c>.</summary>
    public string UserId { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public string Title { get; set; } = "";

    /// <summary>The name of the organization the user belongs to.</summary>
    public string OrganizationName { get; set; } = "";

    public string Email { get; set; } = "";

    public string[] Roles { get; set; } = [];

    public string? ClientId { get; set; }

    public string? VendorId { get; set; }

    /// <summary>
    ///     The prefix of every user's document ID, followed by the user ID. Queries that load a user's document by an ID they
    ///     store, such as the staff dashboard's, prepend it.
    /// </summary>
    public const string IdPrefix = "UserDirectoryUsers/";

    /// <summary>The document ID of a user's document.</summary>
    public static string IdFor(string userId) => IdPrefix + userId;

    /// <summary>The prefix of the document IDs of a tenant's users; the <c>|</c> keeps one tenant's ID from matching another's.</summary>
    public static string TenantPrefix(string tenantId) => $"{IdPrefix}{tenantId}|";
}
