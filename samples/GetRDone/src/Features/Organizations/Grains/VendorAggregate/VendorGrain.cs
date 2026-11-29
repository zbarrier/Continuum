using Continuum.CSharpFunctionalExtensions;
using Continuum.CSharpFunctionalExtensions.Orleans;
using Continuum.Domain.Orleans;

using GetRDone.Organizations.Abstractions.VendorAggregate;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

using Orleans.Providers;

namespace GetRDone.Organizations.Grains.VendorAggregate;

[Authorize]
[GrainType("vendor")]
[LogConsistencyProvider(ProviderName = "EventLog")]
public sealed partial class VendorGrain : EventDrivenGrain<VendorState, VendorEvent>, IVendorGrain
{
    private readonly Func<Exception, Error> _grainCallErrorHandler;

    public VendorGrain(IServiceProvider serviceProvider, ILogger<VendorGrain> logger)
        : base(serviceProvider, "kurrentdb")
    {
        _grainCallErrorHandler = ex => GlobalGrainErrorHandler.Default(ex, logger);
    }

    public Task<Result> IsRegisteredAsync()
        => Task.FromResult(State.IsRegistered
            ? Result.Success()
            : Result.Failure(RequestErrors.NewNotFound("The vendor is not registered.")));
}

[GenerateSerializer]
public sealed partial class VendorState : EventDrivenState<VendorState, VendorEvent>
{
    public VendorState()
    {
        On<VendorRegistered>(Handle);
    }

    [Id(0)] public bool IsRegistered { get; private set; }

    [Id(1)] public string? Name { get; private set; }

    [Id(2)] public string[] LicensedStates { get; private set; } = [];
}
