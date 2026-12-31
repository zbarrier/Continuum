using Continuum.EventSourcing.Orleans.KurrentDB.Tests.Cluster;
using Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Histories;
using Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Ledgers;

using Microsoft.Extensions.DependencyInjection;

using Orleans.TestingHost;

namespace Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream;

/// <summary>
///     Tests for grains with <see cref="Continuum.Orleans.Events.KeepConfirmedEventsAttribute"/>, alone and together with
///     snapshots every 5 events or loading only the 3 most recent events.
/// </summary>
[Collection(ClusterCollection.Name)]
public class ConfirmedHistoryTests(ClusterFixture fixture)
{
    private readonly string _id = Guid.NewGuid().ToString("N");

    private ILogConsistentStorage Storage => (fixture.Cluster.Primary as InProcessSiloHandle
        ?? throw new InvalidOperationException("The primary silo is not running in process.")).SiloHost.Services.GetRequiredService<ILogConsistentStorage>();

    private T Grain<T>() where T : IHistoryGrain => fixture.Cluster.GrainFactory.GetGrain<T>(_id);

    private Task AppendAsync(string grainType, int expectedVersion, params int[] values)
        => Storage.AppendAsync(grainType, GrainId.Create(grainType, _id), values.Select(value => new HistoryAdded(value)).ToArray(), expectedVersion, Guid.NewGuid());

    private static async Task AssertKeptAsync(IHistoryGrain grain, int[]? snapshot, int fromVersion, params int[] values)
    {
        var history = await grain.GetHistoryAsync();
        Assert.Equal(snapshot, history.Snapshot);
        Assert.Equal(fromVersion, history.FromVersion);
        Assert.Equal(values, history.Values);
        Assert.Equal(history.GrainVersion, history.Version);
        Assert.True(history.FromMemory);
    }

    [Fact]
    public async Task Should_Be_Empty_For_A_New_Grain()
        => await AssertKeptAsync(Grain<IWholeHistoryGrain>(), snapshot: null, fromVersion: 0);

    [Fact]
    public async Task Should_Keep_Events_From_Activation_Appends_And_Refreshes()
    {
        var grain = Grain<IWholeHistoryGrain>();
        await AppendAsync(WholeHistoryGrain.GrainTypeName, 0, 1, 2);
        await AssertKeptAsync(grain, null, 0, 1, 2);

        await grain.AddAsync(3, 4);
        await AssertKeptAsync(grain, null, 0, 1, 2, 3, 4);

        // Getting the history does not look for events appended elsewhere, such as by a transaction's coordinator.
        await AppendAsync(WholeHistoryGrain.GrainTypeName, 4, 5);
        await AssertKeptAsync(grain, null, 0, 1, 2, 3, 4);
        await grain.RefreshAsync();
        await AssertKeptAsync(grain, null, 0, 1, 2, 3, 4, 5);
    }

    [Fact]
    public async Task Should_Keep_Each_Event_Once_When_An_Append_Conflicts()
    {
        var grain = Grain<IWholeHistoryGrain>();
        await grain.AddAsync(1);
        await AppendAsync(WholeHistoryGrain.GrainTypeName, 1, 2);

        // The first attempt fails; the grain reads event 2 and appends again.
        await grain.AddAsync(3);

        await AssertKeptAsync(grain, null, 0, 1, 2, 3);
    }

    [Fact]
    public async Task Should_Start_From_The_Latest_Snapshot()
    {
        var grain = Grain<ISnapshotHistoryGrain>();
        await grain.AddAsync(1, 2, 3);
        await AssertKeptAsync(grain, null, 0, 1, 2, 3);

        await grain.AddAsync(4, 5);
        await AssertKeptAsync(grain, [1, 2, 3, 4, 5], 5);

        // The state goes on changing, but the snapshot must not.
        await grain.AddAsync(6, 7);
        await AssertKeptAsync(grain, [1, 2, 3, 4, 5], 5, 6, 7);

        await grain.DeactivateAsync();
        await AssertKeptAsync(grain, [1, 2, 3, 4, 5], 5, 6, 7);

        await grain.AddAsync(8, 9, 10, 11);
        await AssertKeptAsync(grain, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11], 11);
    }

    [Fact]
    public async Task Should_Keep_The_Events_When_Saving_The_Snapshot_Fails()
    {
        var grain = Grain<ISnapshotHistoryGrain>();
        SnapshotTestStorage.FailNextWrite(GrainId.Create(SnapshotHistoryGrain.GrainTypeName, _id), afterStoring: false);

        await grain.AddAsync(1, 2, 3, 4, 5);
        await AssertKeptAsync(grain, null, 0, 1, 2, 3, 4, 5);

        await grain.AddAsync(6);
        await AssertKeptAsync(grain, [1, 2, 3, 4, 5, 6], 6);
    }

    [Fact]
    public async Task Should_Keep_Only_The_Most_Recent_Events_When_Only_Those_Are_Loaded()
    {
        var grain = Grain<IRecentHistoryGrain>();
        await AppendAsync(RecentHistoryGrain.GrainTypeName, 0, 1, 2, 3, 4, 5);
        await AssertKeptAsync(grain, null, 2, 3, 4, 5);

        await grain.AddAsync(6);
        await AssertKeptAsync(grain, null, 3, 4, 5, 6);

        // The grain falls further behind than it reads back, so it starts again from the most recent events.
        await AppendAsync(RecentHistoryGrain.GrainTypeName, 6, 7, 8, 9, 10);
        await grain.RefreshAsync();
        await AssertKeptAsync(grain, null, 7, 8, 9, 10);
    }

    [Fact]
    public async Task Should_Read_The_Most_Recent_Events_From_Storage_When_The_Grain_Does_Not_Keep_Them()
    {
        await AppendAsync(UnkeptHistoryGrain.GrainTypeName, 0, 1, 2, 3, 4, 5);

        var history = await Grain<IUnkeptHistoryGrain>().GetHistoryAsync();

        Assert.Null(history.Snapshot);
        Assert.Equal(2, history.FromVersion);
        Assert.Equal(5, history.Version);
        Assert.Equal([3, 4, 5], history.Values);
        Assert.False(history.FromMemory);
    }

    [Theory]
    [InlineData(5, 7, true, new[] { 6, 7 })]
    [InlineData(6, 7, true, new[] { 7 })]
    [InlineData(5, 6, true, new[] { 6 })]
    [InlineData(4, 7, false, new[] { 5, 6, 7 })]
    [InlineData(0, 2, false, new[] { 1, 2 })]
    public async Task Should_Retrieve_Events_From_Memory_Only_When_All_Are_Kept(int fromVersion, int toVersion, bool fromMemory, int[] values)
    {
        var grain = Grain<ISnapshotHistoryGrain>();
        await grain.AddAsync(1, 2, 3, 4, 5);
        await grain.AddAsync(6, 7);

        var retrieved = await grain.RetrieveAsync(fromVersion, toVersion);

        Assert.Equal(values, retrieved.Values);
        Assert.Equal(fromMemory, retrieved.FromMemory);
    }

    [Fact]
    public async Task Should_Keep_The_Events_Of_A_State_Machine_Grain()
    {
        var grain = fixture.Cluster.GrainFactory.GetGrain<IStateMachineHistoryGrain>(_id);
        await grain.AddAsync(1);
        await grain.AddAsync(2);

        var values = await grain.GetKeptValuesAsync();
        Assert.NotNull(values);
        Assert.Equal([1, 2], values);
    }
}
