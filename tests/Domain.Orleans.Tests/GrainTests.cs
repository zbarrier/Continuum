using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Events;
using Continuum.TypeMapping;

using Microsoft.Extensions.DependencyInjection;

using Orleans.EventSourcing;
using Orleans.Providers;
using Orleans.TestingHost;

namespace Continuum.Domain.Orleans.Tests;

public interface ICounterGrain : IEventDrivenGrain
{
    Task<Result<IStreamTransactionResponse>> Increment(int by, bool failBeforeSave);
    Task<int> GetCount();
    Task<int> GetVersion();
    Task<(int FromVersion, int Version, CounterEvent[] Events)> GetHistory();
}

public interface IDoorGrain : IEventDrivenStateMachineGrain
{
    Task<Result<IStreamTransactionResponse>> Open(bool failBeforeSave);
    Task<DoorStatus> GetStatus();
    Task<int> GetOpenCount();
    Task<(int FromVersion, int Version, DoorEvent[] Events)> GetHistory();
}

[LogConsistencyProvider(ProviderName = GrainTestSiloConfigurator.LogStorage)]
[StorageProvider(ProviderName = GrainTestSiloConfigurator.Storage)]
[KeepConfirmedEvents] // Orleans' own log storage ignores it, so the history is read from storage
public sealed class CounterGrain(IServiceProvider serviceProvider)
    : EventDrivenGrain<CounterState, CounterEvent>(serviceProvider, GrainTestSiloConfigurator.TypeMapperKey), ICounterGrain
{
    public async Task<Result<IStreamTransactionResponse>> Increment(int by, bool failBeforeSave)
    {
        await using var transaction = BeginStreamTransaction();
        transaction.Apply(new CounterIncremented(by));
        if (failBeforeSave)
        {
            throw new InvalidOperationException("Simulated failure before save.");
        }
        return await SaveChanges(transaction);
    }

    public Task<int> GetCount() => Task.FromResult(State.Count);
    public Task<int> GetVersion() => Task.FromResult(Version);

    public async Task<(int FromVersion, int Version, CounterEvent[] Events)> GetHistory()
    {
        var history = await GetConfirmedHistory();
        return (history.FromVersion, history.Version, [.. history.Events]);
    }
}

[LogConsistencyProvider(ProviderName = GrainTestSiloConfigurator.LogStorage)]
[StorageProvider(ProviderName = GrainTestSiloConfigurator.Storage)]
public sealed class DoorGrain(IServiceProvider serviceProvider)
    : EventDrivenStateMachineGrain<DoorState, DoorEvent, DoorStatus, DoorCommand>(serviceProvider, GrainTestSiloConfigurator.TypeMapperKey), IDoorGrain
{
    public async Task<Result<IStreamTransactionResponse>> Open(bool failBeforeSave)
    {
        await using var transaction = BeginStreamTransaction();
        transaction.Apply(new DoorOpened());
        if (failBeforeSave)
        {
            throw new InvalidOperationException("Simulated failure before save.");
        }
        return await SaveChanges(transaction);
    }

    public Task<DoorStatus> GetStatus() => Task.FromResult(State.Status);
    public Task<int> GetOpenCount() => Task.FromResult(State.OpenCount);

    public async Task<(int FromVersion, int Version, DoorEvent[] Events)> GetHistory()
    {
        var history = await GetConfirmedHistory();
        return (history.FromVersion, history.Version, [.. history.Events]);
    }
}

public sealed class GrainTestSiloConfigurator : ISiloConfigurator
{
    public const string LogStorage = "LogStorage";
    public const string Storage = "Default";
    public const string TypeMapperKey = "test";

    public void Configure(ISiloBuilder siloBuilder)
    {
        siloBuilder.AddMemoryGrainStorage(Storage);
        siloBuilder.AddLogStorageBasedLogConsistencyProvider(LogStorage);
        siloBuilder.Services.AddKeyedSingleton<ITypeMapper>(TypeMapperKey, (_, _) =>
        {
            var mapper = new TestTypeMapper();
            mapper.AddType(typeof(DoorOpened), "DoorOpened");
            return mapper;
        });
    }
}

public sealed class GrainClusterFixture : IAsyncLifetime
{
    public TestCluster Cluster { get; } = new TestClusterBuilder(1)
        .AddSiloBuilderConfigurator<GrainTestSiloConfigurator>()
        .Build();

    public async ValueTask InitializeAsync() => await Cluster.DeployAsync();

    public async ValueTask DisposeAsync() => await Cluster.StopAllSilosAsync();
}

public class GrainTests(GrainClusterFixture fixture) : IClassFixture<GrainClusterFixture>
{
    private IGrainFactory Grains => fixture.Cluster.GrainFactory;

    [Fact]
    public async Task EventDrivenGrain_SuccessfulSave_AppliesEventsAndReturnsChanges()
    {
        var grain = Grains.GetGrain<ICounterGrain>(Guid.NewGuid().ToString());

        var result = await grain.Increment(3, failBeforeSave: false);

        Assert.True(result.IsSuccess);
        var change = Assert.Single(result.Value.Changes);
        Assert.Equal("CounterIncremented", change.EventType);
        Assert.Equal(1, result.Value.Version);
        Assert.Equal(3, await grain.GetCount());
        Assert.Equal(1, await grain.GetVersion());
    }

    [Fact]
    public async Task EventDrivenGrain_FailureBeforeSave_LeavesGrainStateUnchanged()
    {
        var grain = Grains.GetGrain<ICounterGrain>(Guid.NewGuid().ToString());
        await grain.Increment(2, failBeforeSave: false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => grain.Increment(5, failBeforeSave: true));

        Assert.Equal(2, await grain.GetCount());
        Assert.Equal(1, await grain.GetVersion());
    }

    [Fact]
    public async Task EventDrivenGrain_LoadGivenEvents_SetsInitialState()
    {
        var grain = Grains.GetGrain<ICounterGrain>(Guid.NewGuid().ToString());

        await grain.LoadGivenEvents(new CounterIncremented(4), new CounterIncremented(6));

        Assert.Equal(10, await grain.GetCount());
    }

    [Fact]
    public async Task EventDrivenGrain_GetConfirmedHistory_ReadsStorageWhenTheProviderDoesNotKeepEvents()
    {
        var grain = Grains.GetGrain<ICounterGrain>(Guid.NewGuid().ToString());
        await grain.Increment(2, failBeforeSave: false);
        await grain.Increment(3, failBeforeSave: false);

        var history = await grain.GetHistory();

        Assert.Equal((0, 2), (history.FromVersion, history.Version));
        Assert.Equal([new CounterIncremented(2), new CounterIncremented(3)], history.Events);
    }

    [Fact]
    public async Task EventDrivenStateMachineGrain_GetConfirmedHistory_ReadsStorageWhenEventsAreNotKept()
    {
        var grain = Grains.GetGrain<IDoorGrain>(Guid.NewGuid().ToString());
        await grain.Open(failBeforeSave: false);

        var history = await grain.GetHistory();

        Assert.Equal((0, 1), (history.FromVersion, history.Version));
        Assert.IsType<DoorOpened>(Assert.Single(history.Events));
    }

    [Fact]
    public async Task EventDrivenStateMachineGrain_SuccessfulSave_TransitionsGrainState()
    {
        var grain = Grains.GetGrain<IDoorGrain>(Guid.NewGuid().ToString());

        var result = await grain.Open(failBeforeSave: false);

        Assert.True(result.IsSuccess);
        Assert.Equal("DoorOpened", Assert.Single(result.Value.Changes).EventType);
        Assert.Equal(DoorStatus.Open, await grain.GetStatus());
        Assert.Equal(1, await grain.GetOpenCount());
    }

    [Fact]
    public async Task EventDrivenStateMachineGrain_FailureBeforeSave_LeavesGrainStateUnchanged()
    {
        var grain = Grains.GetGrain<IDoorGrain>(Guid.NewGuid().ToString());

        await Assert.ThrowsAsync<InvalidOperationException>(() => grain.Open(failBeforeSave: true));

        Assert.Equal(DoorStatus.Closed, await grain.GetStatus());
        Assert.Equal(0, await grain.GetOpenCount());
    }
}
