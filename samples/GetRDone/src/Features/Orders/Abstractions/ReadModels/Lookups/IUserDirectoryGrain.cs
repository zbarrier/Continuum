using Orleans.Concurrency;

namespace GetRDone.Orders.Abstractions.ReadModels;

/// <summary>
///     The users of a tenant, its clients and its vendors, with the names of their organizations, projected from the
///     Organizations feature's events. It is eventually consistent and is for showing names; ask a user's grain who they
///     are to check what they may do.
/// </summary>
public interface IUserDirectoryGrain : IGrainWithStringKey
{
    [ReadOnly]
    Task<UserDirectoryEntry[]> GetUsersAsync();
}

/// <summary>
///     A user of the tenant: a client user has a <see cref="ClientId"/>, a vendor user a <see cref="VendorId"/>, and the
///     tenant's own users (its staff and automation accounts) neither.
/// </summary>
/// <param name="Roles">The <see cref="SharedKernel.UserRoles"/> the user is given.</param>
[GenerateSerializer, Immutable]
public sealed record UserDirectoryEntry(
    string UserId,
    string DisplayName,
    string Title,
    string OrganizationName,
    string Email,
    string[] Roles,
    string? ClientId,
    string? VendorId);
