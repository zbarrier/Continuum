using GetRDone.Orders.Projections.RavenDB.UserDirectory;

using Raven.Client.Documents;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>The names of the users, clients and vendors an order page shows, from the user directory's documents.</summary>
/// <remarks>
///     The order page projections store user, client and vendor IDs and turn them into names when they are read. Stream
///     deliveries carry no signed-in user, so a projection can't look names up while it applies an event; reading them with
///     the page keeps them current. Only the documents of the IDs the page shows are loaded, in one request to RavenDB. The
///     RavenDB lists load the names they show in their queries instead.
/// </remarks>
internal sealed class UserDirectoryNames
{
    // RavenDB returns a null value for an ID whose document doesn't exist, though its types don't say so.
    private readonly IReadOnlyDictionary<string, UserDirectoryUser> _users;
    private readonly IReadOnlyDictionary<string, UserDirectoryOrganization> _organizations;

    private UserDirectoryNames(
        IReadOnlyDictionary<string, UserDirectoryUser> users, IReadOnlyDictionary<string, UserDirectoryOrganization> organizations)
    {
        _users = users;
        _organizations = organizations;
    }

    /// <summary>Loads the directory's documents of the users and of the clients and vendors (organizations) given.</summary>
    public static async Task<UserDirectoryNames> LoadAsync(
        IDocumentStore store, IEnumerable<string?> userIds, IEnumerable<string?> organizationIds)
    {
        var userDocumentIds = DocumentIds(userIds, UserDirectoryUser.IdFor);
        var organizationDocumentIds = DocumentIds(organizationIds, UserDirectoryOrganization.IdFor);

        using var session = store.OpenAsyncSession();
        var users = userDocumentIds.Length > 0
            ? session.Advanced.Lazily.LoadAsync<UserDirectoryUser>(userDocumentIds)
            : null;
        var organizations = organizationDocumentIds.Length > 0
            ? session.Advanced.Lazily.LoadAsync<UserDirectoryOrganization>(organizationDocumentIds)
            : null;
        await session.Advanced.Eagerly.ExecuteAllPendingLazyOperationsAsync();

        return new(
            users is null ? new Dictionary<string, UserDirectoryUser>() : await users.Value,
            organizations is null ? new Dictionary<string, UserDirectoryOrganization>() : await organizations.Value);
    }

    /// <summary>The user's display name, or null when the directory doesn't know them.</summary>
    public string? UserName(string? userId) => User(userId)?.DisplayName;

    /// <summary>The name of the organization the user works for, or null when the directory doesn't know them.</summary>
    public string? OrganizationName(string? userId) => User(userId)?.OrganizationName;

    /// <summary>The client's name, or null when the directory doesn't know the client.</summary>
    public string? ClientName(string? clientId) => Organization(clientId)?.Name;

    /// <summary>The vendor's name, or null when the directory doesn't know the vendor.</summary>
    public string? VendorName(string? vendorId) => Organization(vendorId)?.Name;

    private UserDirectoryUser? User(string? userId)
        => userId is not null ? _users.GetValueOrDefault(UserDirectoryUser.IdFor(userId)) : null;

    private UserDirectoryOrganization? Organization(string? organizationId)
        => organizationId is not null ? _organizations.GetValueOrDefault(UserDirectoryOrganization.IdFor(organizationId)) : null;

    private static string[] DocumentIds(IEnumerable<string?> ids, Func<string, string> documentIdFor)
        => ids.OfType<string>().Distinct(StringComparer.Ordinal).Select(documentIdFor).ToArray();
}
