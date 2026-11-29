using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.TypeMapping;

namespace GetRDone.Organizations.Abstractions.UserAggregate;

public partial interface IUserGrain
{
    /// <summary>
    ///     Adds the user to the tenant as one of the AMC's staff or an automation account. Rejected when the tenant isn't
    ///     registered, or the user they report to isn't one of the tenant's users. Adding them again records nothing, and
    ///     adding a user of another organization is rejected. Only the tenant admin and the Seed Script may add users.
    /// </summary>
    Task<Result<AddTenantUserResponse>> AddTenantUserAsync(AddTenantUserCommand command);
}

/// <param name="DisplayName">The name the user is shown by.</param>
/// <param name="Title">The user's job title.</param>
/// <param name="Email">The user's email address.</param>
/// <param name="Roles">The <see cref="SharedKernel.UserRoles"/> the user is given; at least one.</param>
/// <param name="ReportsToUserId">The tenant user they report to, if any.</param>
[Alias("Organizations.AddTenantUserCommand.V1"), GenerateSerializer, Immutable]
public sealed record AddTenantUserCommand(string DisplayName, string Title, string Email, string[] Roles, string? ReportsToUserId);

[Alias("Organizations.AddTenantUserResponse.V1"), GenerateSerializer, Immutable]
public sealed class AddTenantUserResponse(IReadOnlyList<IChange> changes, int version) : CommandResponseWithChangesBase(changes, version);

/// <summary>A user was added to the tenant.</summary>
[Alias("Organizations.TenantUserAdded.V1"), DomainEventType("Organizations.TenantUserAdded.V1"), GenerateSerializer, Immutable]
public sealed class TenantUserAdded : UserEvent
{
    [Id(0)] public required string UserId { get; init; }
    [Id(1)] public required string TenantId { get; init; }
    [Id(2)] public required string DisplayName { get; init; }
    [Id(3)] public required string Title { get; init; }
    [Id(4)] public required string Email { get; init; }
    [Id(5)] public required string[] Roles { get; init; }
    [Id(6)] public string? ReportsToUserId { get; init; }
}
