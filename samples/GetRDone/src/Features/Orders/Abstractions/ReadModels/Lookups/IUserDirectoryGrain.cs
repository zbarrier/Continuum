using Continuum.CSharpFunctionalExtensions;

using GetRDone.SharedKernel;

using Orleans.Concurrency;

namespace GetRDone.Orders.Abstractions.ReadModels;

/// <summary>
///     The users of a tenant and the client each client user belongs to. The sample seeds them per tenant instead of
///     projecting them from user events.
/// </summary>
public interface IUserDirectoryGrain : IGrainWithStringKey
{
    [ReadOnly]
    Task<UserDirectoryEntry[]> GetUsersAsync();

    /// <summary>Succeeds when the user is a client user of the client.</summary>
    [ReadOnly]
    Task<Result> IsClientUserAsync(UserId userId, ClientId clientId);

    /// <summary>Succeeds when the user is one of the AMC's staff: not a client user, a vendor user or an automation account.</summary>
    [ReadOnly]
    Task<Result> IsStaffUserAsync(UserId userId);
}

/// <summary>A user of the tenant: a client user has a <see cref="ClientId"/>, a vendor user a <see cref="VendorId"/>, and the AMC's staff neither.</summary>
[GenerateSerializer, Immutable]
public sealed record UserDirectoryEntry(
    string UserId,
    string DisplayName,
    string Title,
    string OrganizationName,
    string Email,
    string? ClientId,
    string? VendorId = null)
{
    /// <summary>
    ///     The title of the AMC staff member who assigns new orders, and so is told about them. A full application would
    ///     find them by their permissions instead of their title.
    /// </summary>
    public const string ClientServicesDirectorTitle = "Client Services Director";

    /// <summary>The title of the automation accounts, which act for the AMC but are not its staff.</summary>
    public const string AutomationTitle = "Automation";
}
