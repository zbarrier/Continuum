using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;
using Continuum.Orleans.Tenancy;

using Orleans.Concurrency;

namespace GetRDone.Organizations.Abstractions.TenantAggregate;

/// <summary>
///     The AMC itself, such as Summit Valuation Partners. Each tenant has one tenant grain, keyed
///     <c>{TenantId}|default</c>, so its events go to the stream <c>tenant-{TenantId}|default</c>.
/// </summary>
public partial interface ITenantGrain : IEventDrivenGrain
{
    /// <summary>Succeeds when the tenant is registered, and fails with not found when it isn't.</summary>
    [ReadOnly]
    Task<Result> IsRegisteredAsync();
}

[GenerateSerializer, Immutable]
public abstract class TenantEvent : DomainEvent;

public static class TenantGrainFactoryExtensions
{
    /// <summary>The key of a tenant's tenant grain after the tenant ID.</summary>
    public const string DefaultKey = "default";

    /// <summary>Gets the tenant grain of <paramref name="tenantId"/>.</summary>
    public static ITenantGrain GetTenantGrain(this IGrainFactory grainFactory, string? tenantId)
        => grainFactory.GetGrain<ITenantGrain>(TenantKey.Create(tenantId, DefaultKey));
}
