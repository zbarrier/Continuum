using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;

using Orleans.Concurrency;

namespace GetRDone.Organizations.Abstractions.ClientAggregate;

/// <summary>
///     A client of the AMC, such as a bank, that orders appraisals, keyed by its client ID (<c>{TenantId}|{Key}</c>), so
///     its events go to the stream <c>client-{TenantId}|{Key}</c>.
/// </summary>
public partial interface IClientGrain : IEventDrivenGrain
{
    /// <summary>Succeeds when the client is registered, and fails with not found when it isn't.</summary>
    [ReadOnly]
    Task<Result> IsRegisteredAsync();
}

[GenerateSerializer, Immutable]
public abstract class ClientEvent : DomainEvent;
