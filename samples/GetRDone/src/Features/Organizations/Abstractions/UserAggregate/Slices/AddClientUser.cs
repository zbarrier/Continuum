using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.TypeMapping;

namespace GetRDone.Organizations.Abstractions.UserAggregate;

public partial interface IUserGrain
{
    /// <summary>
    ///     Adds the user to one of the tenant's clients. Rejected when the client isn't registered, or the user they report
    ///     to isn't one of the client's users. Adding them again records nothing, and adding a user of another organization
    ///     is rejected. Only the tenant admin and the Seed Script may add users.
    /// </summary>
    Task<Result<AddClientUserResponse>> AddClientUserAsync(AddClientUserCommand command);
}

/// <param name="ClientId">The client the user belongs to.</param>
/// <param name="DisplayName">The name the user is shown by.</param>
/// <param name="Title">The user's job title.</param>
/// <param name="Email">The user's email address.</param>
/// <param name="Roles">The <see cref="SharedKernel.UserRoles"/> the user is given; at least one.</param>
/// <param name="ReportsToUserId">The client user they report to, if any.</param>
[Alias("Organizations.AddClientUserCommand.V1"), GenerateSerializer, Immutable]
public sealed record AddClientUserCommand(string ClientId, string DisplayName, string Title, string Email, string[] Roles, string? ReportsToUserId);

[Alias("Organizations.AddClientUserResponse.V1"), GenerateSerializer, Immutable]
public sealed class AddClientUserResponse(IReadOnlyList<IChange> changes, int version) : CommandResponseWithChangesBase(changes, version);

/// <summary>A user was added to one of the tenant's clients.</summary>
[Alias("Organizations.ClientUserAdded.V1"), DomainEventType("Organizations.ClientUserAdded.V1"), GenerateSerializer, Immutable]
public sealed class ClientUserAdded : UserEvent
{
    [Id(0)] public required string UserId { get; init; }
    [Id(1)] public required string ClientId { get; init; }
    [Id(2)] public required string DisplayName { get; init; }
    [Id(3)] public required string Title { get; init; }
    [Id(4)] public required string Email { get; init; }
    [Id(5)] public required string[] Roles { get; init; }
    [Id(6)] public string? ReportsToUserId { get; init; }
}
