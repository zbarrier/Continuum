using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.Organizations.Abstractions.VendorAggregate;

using Raven.Client.Documents;
using Raven.Client.Documents.Session;

namespace GetRDone.Orders.Projections.RavenDB.UserDirectory;

/// <summary>
///     Projects the Organizations events into the user directory: one <see cref="UserDirectoryOrganization"/> per
///     organization and one <see cref="UserDirectoryUser"/> per user, with their organization's name. The Subscriptions
///     Worker runs it on the tenant, client, vendor and user streams.
/// </summary>
/// <remarks>
///     A user is only added to a registered organization, so the organization's event is always earlier in <c>$all</c> than
///     its users'. Organizations and users are never changed once added, so an event seen again leaves its document as it is.
/// </remarks>
public sealed class UserDirectoryProjection(IDocumentStore store) : RavenDBProjection(store)
{
    protected override async Task ApplyAsync(IAsyncDocumentSession session, IReadOnlyList<object> events, CancellationToken cancellationToken)
    {
        var organizations = await session.LoadAsync<UserDirectoryOrganization>(
            events.Select(OrganizationIdOf).OfType<string>().Distinct().Select(UserDirectoryOrganization.IdFor), cancellationToken);
        var users = await session.LoadAsync<UserDirectoryUser>(
            events.Select(UserIdOf).OfType<string>().Distinct().Select(UserDirectoryUser.IdFor), cancellationToken);

        foreach (var evt in events)
        {
            switch (evt)
            {
                case TenantRegistered registered:
                    await RegisterAsync(registered.TenantId, registered.Name);
                    break;

                case ClientRegistered registered:
                    await RegisterAsync(registered.ClientId, registered.Name);
                    break;

                case VendorRegistered registered:
                    await RegisterAsync(registered.VendorId, registered.Name);
                    break;

                case TenantUserAdded added:
                    await AddAsync(added.UserId, added.TenantId, added.DisplayName, added.Title, added.Email, added.Roles,
                        clientId: null, vendorId: null);
                    break;

                case ClientUserAdded added:
                    await AddAsync(added.UserId, added.ClientId, added.DisplayName, added.Title, added.Email, added.Roles,
                        clientId: added.ClientId, vendorId: null);
                    break;

                case VendorUserAdded added:
                    await AddAsync(added.UserId, added.VendorId, added.DisplayName, added.Title, added.Email, added.Roles,
                        clientId: null, vendorId: added.VendorId);
                    break;
            }
        }

        async Task RegisterAsync(string organizationId, string name)
        {
            var id = UserDirectoryOrganization.IdFor(organizationId);
            if (organizations[id] is not null)
            {
                return;
            }

            var organization = new UserDirectoryOrganization { Id = id, OrganizationId = organizationId, Name = name };
            await session.StoreAsync(organization, string.Empty, id, cancellationToken);
            organizations[id] = organization;
        }

        async Task AddAsync(string userId, string organizationId, string displayName, string title, string email, string[] roles,
            string? clientId, string? vendorId)
        {
            var id = UserDirectoryUser.IdFor(userId);
            if (users[id] is not null)
            {
                return;
            }

            TenantKey.Split(userId, out var tenantId, out _);
            var user = new UserDirectoryUser
            {
                Id = id,
                // User IDs are always tenant-qualified; one that isn't would be in no tenant's directory.
                TenantId = tenantId ?? "",
                UserId = userId,
                DisplayName = displayName,
                Title = title,
                OrganizationName = organizations[UserDirectoryOrganization.IdFor(organizationId)]?.Name ?? "",
                Email = email,
                Roles = roles,
                ClientId = clientId,
                VendorId = vendorId
            };
            await session.StoreAsync(user, string.Empty, id, cancellationToken);
            users[id] = user;
        }
    }

    private static string? OrganizationIdOf(object evt) => evt switch
    {
        TenantRegistered registered => registered.TenantId,
        ClientRegistered registered => registered.ClientId,
        VendorRegistered registered => registered.VendorId,
        TenantUserAdded added => added.TenantId,
        ClientUserAdded added => added.ClientId,
        VendorUserAdded added => added.VendorId,
        _ => null
    };

    private static string? UserIdOf(object evt) => evt switch
    {
        TenantUserAdded added => added.UserId,
        ClientUserAdded added => added.UserId,
        VendorUserAdded added => added.UserId,
        _ => null
    };
}
