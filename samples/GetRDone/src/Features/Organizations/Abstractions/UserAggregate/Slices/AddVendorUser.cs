using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.TypeMapping;

namespace GetRDone.Organizations.Abstractions.UserAggregate;

public partial interface IUserGrain
{
    /// <summary>
    ///     Adds the user to one of the tenant's vendors. Rejected when the vendor isn't registered, or the user they report
    ///     to isn't one of the vendor's users. Adding them again records nothing, and adding a user of another organization
    ///     is rejected. Only the tenant admin and the Seed Script may add users.
    /// </summary>
    Task<Result<AddVendorUserResponse>> AddVendorUserAsync(AddVendorUserCommand command);
}

/// <param name="VendorId">The vendor the user belongs to.</param>
/// <param name="DisplayName">The name the user is shown by.</param>
/// <param name="Title">The user's job title.</param>
/// <param name="Email">The user's email address.</param>
/// <param name="Roles">The <see cref="SharedKernel.UserRoles"/> the user is given; at least one.</param>
/// <param name="ReportsToUserId">The vendor user they report to, if any.</param>
[Alias("Organizations.AddVendorUserCommand.V1"), GenerateSerializer, Immutable]
public sealed record AddVendorUserCommand(string VendorId, string DisplayName, string Title, string Email, string[] Roles, string? ReportsToUserId);

[Alias("Organizations.AddVendorUserResponse.V1"), GenerateSerializer, Immutable]
public sealed class AddVendorUserResponse(IReadOnlyList<IChange> changes, int version) : CommandResponseWithChangesBase(changes, version);

/// <summary>A user was added to one of the tenant's vendors.</summary>
[Alias("Organizations.VendorUserAdded.V1"), DomainEventType("Organizations.VendorUserAdded.V1"), GenerateSerializer, Immutable]
public sealed class VendorUserAdded : UserEvent
{
    [Id(0)] public required string UserId { get; init; }
    [Id(1)] public required string VendorId { get; init; }
    [Id(2)] public required string DisplayName { get; init; }
    [Id(3)] public required string Title { get; init; }
    [Id(4)] public required string Email { get; init; }
    [Id(5)] public required string[] Roles { get; init; }
    [Id(6)] public string? ReportsToUserId { get; init; }
}
