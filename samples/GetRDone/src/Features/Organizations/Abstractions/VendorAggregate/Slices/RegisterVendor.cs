using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.TypeMapping;

namespace GetRDone.Organizations.Abstractions.VendorAggregate;

public partial interface IVendorGrain
{
    /// <summary>
    ///     Registers the vendor under its name with the states it is licensed to appraise in. Registering it again records
    ///     nothing. Only the tenant admin and the Seed Script may register vendors.
    /// </summary>
    Task<Result<RegisterVendorResponse>> RegisterVendorAsync(RegisterVendorCommand command);
}

/// <param name="Name">The vendor's name.</param>
/// <param name="LicensedStates">The two-letter postal abbreviations of the states the vendor is licensed in.</param>
[Alias("Organizations.RegisterVendorCommand.V1"), GenerateSerializer, Immutable]
public sealed record RegisterVendorCommand(string Name, string[] LicensedStates);

[Alias("Organizations.RegisterVendorResponse.V1"), GenerateSerializer, Immutable]
public sealed class RegisterVendorResponse(IReadOnlyList<IChange> changes, int version) : CommandResponseWithChangesBase(changes, version);

/// <summary>The vendor was registered.</summary>
[Alias("Organizations.VendorRegistered.V1"), DomainEventType("Organizations.VendorRegistered.V1"), GenerateSerializer, Immutable]
public sealed class VendorRegistered : VendorEvent
{
    [Id(0)] public required string VendorId { get; init; }
    [Id(1)] public required string Name { get; init; }
    [Id(2)] public required string[] LicensedStates { get; init; }
}
