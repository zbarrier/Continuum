using Continuum.CSharpFunctionalExtensions;
using Continuum.CSharpFunctionalExtensions.Orleans;
using Continuum.Domain.Orleans;

using GetRDone.Organizations.Abstractions.TenantAggregate;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

using Orleans.Providers;

namespace GetRDone.Organizations.Grains.TenantAggregate;

[Authorize]
[GrainType("tenant")]
[LogConsistencyProvider(ProviderName = "EventLog")]
public sealed partial class TenantGrain : EventDrivenGrain<TenantState, TenantEvent>, ITenantGrain
{
    private readonly Func<Exception, Error> _grainCallErrorHandler;

    public TenantGrain(IServiceProvider serviceProvider, ILogger<TenantGrain> logger)
        : base(serviceProvider, "kurrentdb")
    {
        _grainCallErrorHandler = ex => GlobalGrainErrorHandler.Default(ex, logger);
    }

    public Task<Result> IsRegisteredAsync()
        => Task.FromResult(State.IsRegistered
            ? Result.Success()
            : Result.Failure(RequestErrors.NewNotFound("The tenant is not registered.")));
}

[GenerateSerializer]
public sealed partial class TenantState : EventDrivenState<TenantState, TenantEvent>
{
    public TenantState()
    {
        On<TenantRegistered>(Handle);
    }

    [Id(0)] public bool IsRegistered { get; private set; }

    [Id(1)] public string? Name { get; private set; }
}
