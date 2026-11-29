using Continuum.CSharpFunctionalExtensions;
using Continuum.CSharpFunctionalExtensions.Orleans;
using Continuum.Domain.Orleans;

using GetRDone.Organizations.Abstractions.ClientAggregate;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

using Orleans.Providers;

namespace GetRDone.Organizations.Grains.ClientAggregate;

[Authorize]
[GrainType("client")]
[LogConsistencyProvider(ProviderName = "EventLog")]
public sealed partial class ClientGrain : EventDrivenGrain<ClientState, ClientEvent>, IClientGrain
{
    private readonly Func<Exception, Error> _grainCallErrorHandler;

    public ClientGrain(IServiceProvider serviceProvider, ILogger<ClientGrain> logger)
        : base(serviceProvider, "kurrentdb")
    {
        _grainCallErrorHandler = ex => GlobalGrainErrorHandler.Default(ex, logger);
    }

    public Task<Result> IsRegisteredAsync()
        => Task.FromResult(State.IsRegistered
            ? Result.Success()
            : Result.Failure(RequestErrors.NewNotFound("The client is not registered.")));
}

[GenerateSerializer]
public sealed partial class ClientState : EventDrivenState<ClientState, ClientEvent>
{
    public ClientState()
    {
        On<ClientRegistered>(Handle);
    }

    [Id(0)] public bool IsRegistered { get; private set; }

    [Id(1)] public string? Name { get; private set; }
}
