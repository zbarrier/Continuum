using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.TypeMapping;

namespace GetRDone.Organizations.Abstractions.ClientAggregate;

public partial interface IClientGrain
{
    /// <summary>
    ///     Registers the client under its name. Registering it again records nothing. Only the tenant admin and the Seed
    ///     Script may register clients.
    /// </summary>
    Task<Result<RegisterClientResponse>> RegisterClientAsync(RegisterClientCommand command);
}

[Alias("Organizations.RegisterClientCommand.V1"), GenerateSerializer, Immutable]
public sealed record RegisterClientCommand(string Name);

[Alias("Organizations.RegisterClientResponse.V1"), GenerateSerializer, Immutable]
public sealed class RegisterClientResponse(IReadOnlyList<IChange> changes, int version) : CommandResponseWithChangesBase(changes, version);

/// <summary>The client was registered.</summary>
[Alias("Organizations.ClientRegistered.V1"), DomainEventType("Organizations.ClientRegistered.V1"), GenerateSerializer, Immutable]
public sealed class ClientRegistered : ClientEvent
{
    [Id(0)] public required string ClientId { get; init; }
    [Id(1)] public required string Name { get; init; }
}
