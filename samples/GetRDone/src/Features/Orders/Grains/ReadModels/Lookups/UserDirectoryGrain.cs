using Continuum.Orleans.Tenancy;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Projections.RavenDB.UserDirectory;

using Microsoft.AspNetCore.Authorization;

using Orleans.Concurrency;

using Raven.Client.Documents;

namespace GetRDone.Orders.Grains.ReadModels;

/// <summary>
///     Reads the tenant's users from the RavenDB documents the Subscriptions Worker's <see cref="UserDirectoryProjection"/>
///     keeps, by their document ID prefix, so it needs no index and returns all the projection has saved. A stateless worker
///     keyed <c>{tenantId}|default</c>.
/// </summary>
[StatelessWorker]
[GrainType("userDirectory")]
[Authorize]
public sealed class UserDirectoryGrain(IDocumentStore store) : Grain, IUserDirectoryGrain
{
    public async Task<UserDirectoryEntry[]> GetUsersAsync()
    {
        TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);
        if (tenantId is null)
        {
            return [];
        }

        var users = await RavenDBPrefixLoader.LoadAllAsync<UserDirectoryUser>(store, UserDirectoryUser.TenantPrefix(tenantId));
        return users
            .Select(user => new UserDirectoryEntry(user.UserId, user.DisplayName, user.Title, user.OrganizationName, user.Email,
                user.Roles, user.ClientId, user.VendorId))
            .ToArray();
    }
}
