using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.TypeMapping;

namespace GetRDone.Organizations.Abstractions.TenantAggregate;

public partial interface ITenantGrain
{
    /// <summary>
    ///     Registers the tenant under its name. Registering it again records nothing. Only the tenant admin and the Seed
    ///     Script may register it.
    /// </summary>
    Task<Result<RegisterTenantResponse>> RegisterTenantAsync(RegisterTenantCommand command);
}

[Alias("Organizations.RegisterTenantCommand.V1"), GenerateSerializer, Immutable]
public sealed record RegisterTenantCommand(string Name);

[Alias("Organizations.RegisterTenantResponse.V1"), GenerateSerializer, Immutable]
public sealed class RegisterTenantResponse(IReadOnlyList<IChange> changes, int version) : CommandResponseWithChangesBase(changes, version);

/// <summary>The tenant was registered.</summary>
[Alias("Organizations.TenantRegistered.V1"), DomainEventType("Organizations.TenantRegistered.V1"), GenerateSerializer, Immutable]
public sealed class TenantRegistered : TenantEvent
{
    [Id(0)] public required string TenantId { get; init; }
    [Id(1)] public required string Name { get; init; }
}
