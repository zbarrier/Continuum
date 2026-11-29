using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;

using Orleans.Concurrency;

namespace GetRDone.Organizations.Abstractions.VendorAggregate;

/// <summary>
///     A vendor, such as an appraisal firm, that the AMC assigns orders to, keyed by its vendor ID
///     (<c>{TenantId}|{Key}</c>), so its events go to the stream <c>vendor-{TenantId}|{Key}</c>.
/// </summary>
public partial interface IVendorGrain : IEventDrivenGrain
{
    /// <summary>Succeeds when the vendor is registered, and fails with not found when it isn't.</summary>
    [ReadOnly]
    Task<Result> IsRegisteredAsync();
}

[GenerateSerializer, Immutable]
public abstract class VendorEvent : DomainEvent;
