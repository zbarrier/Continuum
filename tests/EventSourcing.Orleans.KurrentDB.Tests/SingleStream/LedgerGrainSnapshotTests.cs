using Continuum.EventSourcing.Orleans.KurrentDB.Tests.Cluster;
using Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Ledgers;

using Microsoft.Extensions.DependencyInjection;

using Orleans.TestingHost;

namespace Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream;

/// <summary>
///     Tests for a grain with <see cref="Continuum.Orleans.Events.SnapshotEveryAttribute"/>, which saves a snapshot every
///     <see cref="LedgerGrain.SnapshotEventCount"/> (5) events.
/// </summary>
[Collection(ClusterCollection.Name)]
public class LedgerGrainSnapshotTests(ClusterFixture fixture)
{
    private const string StateName = "ledger-snapshot-v2";

    private readonly GrainId _grainId = GrainId.Create(LedgerGrain.GrainTypeName, Guid.NewGuid().ToString("N"));

    private ILogConsistentStorage Storage => (fixture.Cluster.Primary as InProcessSiloHandle
        ?? throw new InvalidOperationException("The primary silo is not running in process.")).SiloHost.Services.GetRequiredService<ILogConsistentStorage>();

    private ILedgerGrain Ledger => fixture.Cluster.GrainFactory.GetGrain<ILedgerGrain>(_grainId.Key.ToString()!);

    private SnapshotWithMetaData<LedgerState>? Snapshot => SnapshotTestStorage.Find<SnapshotWithMetaData<LedgerState>>(StateName, _grainId);

    private Task AppendAsync(params int[] values)
        => Storage.AppendAsync(LedgerGrain.GrainTypeName, _grainId, values.Select(value => new LedgerEntryAdded(value)).ToArray(), 0, Guid.NewGuid());

    private void PutSnapshot(int logVersion, int snapshotVersion, params int[] values)
        => SnapshotTestStorage.Put(StateName, _grainId, new SnapshotWithMetaData<LedgerState>(new LedgerState { Values = [.. values] })
        {
            LogVersion = logVersion,
            SnapshotVersion = snapshotVersion,
        });

    private void AssertSnapshot(int logVersion, params int[] values)
    {
        var snapshot = Snapshot;
        Assert.NotNull(snapshot);
        Assert.Equal(logVersion, snapshot.LogVersion);
        Assert.Equal(LedgerGrain.SnapshotVersion, snapshot.SnapshotVersion);
        Assert.Equal(values, snapshot.Snapshot.Values);
    }

    private async Task AssertValuesAsync(params int[] values)
    {
        var loaded = await Ledger.GetAsync();
        Assert.Equal(values, loaded.Values);
    }

    [Fact]
    public async Task Should_Save_A_Snapshot_Only_Every_So_Many_Events()
    {
        await Ledger.AddAsync(1);
        await Ledger.AddAsync(2, 3, 4);
        Assert.Null(Snapshot);

        await Ledger.AddAsync(5);
        AssertSnapshot(5, 1, 2, 3, 4, 5);

        await Ledger.AddAsync(6, 7, 8, 9);
        AssertSnapshot(5, 1, 2, 3, 4, 5);

        // Events appended together are never split, so this snapshot is saved at 11 rather than 10.
        await Ledger.AddAsync(10, 11);
        AssertSnapshot(11, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11);
        Assert.Equal(2, SnapshotTestStorage.WriteCount(_grainId));
    }

    [Fact]
    public async Task Should_Continue_From_The_Last_Snapshot_After_Reactivation()
    {
        await Ledger.AddAsync(1, 2, 3, 4, 5);
        await Ledger.AddAsync(6, 7);
        await Ledger.DeactivateAsync();

        var loaded = await Ledger.GetAsync();
        Assert.Equal(7, loaded.Version);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], loaded.Values);

        // The count goes on from the snapshot, not from the activation.
        await Ledger.AddAsync(8, 9);
        AssertSnapshot(5, 1, 2, 3, 4, 5);
        await Ledger.AddAsync(10);
        AssertSnapshot(10, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10);
    }

    [Fact]
    public async Task Should_Apply_Only_The_Events_After_The_Snapshot()
    {
        await AppendAsync(1, 2, 3, 4, 5, 6, 7);
        // A value no event has shows that the state came from the snapshot.
        PutSnapshot(5, LedgerGrain.SnapshotVersion, 100);

        var loaded = await Ledger.GetAsync();

        Assert.Equal(7, loaded.Version);
        Assert.Equal([100, 6, 7], loaded.Values);
        Assert.Equal(0, SnapshotTestStorage.WriteCount(_grainId));
    }

    [Fact]
    public async Task Should_Save_A_Snapshot_After_Reading_Events_Another_Grain_Appended()
    {
        // The events of a transaction participant are appended by the coordinating grain in the same way.
        await AppendAsync(1, 2, 3, 4, 5, 6);

        await Ledger.GetAsync();

        AssertSnapshot(6, 1, 2, 3, 4, 5, 6);
    }

    [Fact]
    public async Task Should_Replace_A_Snapshot_Saved_With_Another_Version()
    {
        await AppendAsync(1, 2, 3, 4, 5, 6);
        PutSnapshot(5, LedgerGrain.SnapshotVersion - 1, 100);

        var loaded = await Ledger.GetAsync();

        Assert.Equal([1, 2, 3, 4, 5, 6], loaded.Values);
        AssertSnapshot(6, 1, 2, 3, 4, 5, 6);
    }

    [Fact]
    public async Task Should_Read_The_Log_When_The_Snapshot_Cannot_Be_Read()
    {
        await AppendAsync(1, 2, 3, 4, 5, 6);
        SnapshotTestStorage.PutUnreadable(StateName, _grainId, returnsETag: false);

        await AssertValuesAsync(1, 2, 3, 4, 5, 6);
        Assert.Equal(7, await Ledger.AddAsync(7));

        await AssertValuesAsync(1, 2, 3, 4, 5, 6, 7);
        Assert.Equal(0, SnapshotTestStorage.WriteCount(_grainId));
    }

    [Fact]
    public async Task Should_Replace_A_Snapshot_That_Was_Found_But_Cannot_Be_Deserialized()
    {
        await AppendAsync(1, 2, 3, 4, 5, 6);
        SnapshotTestStorage.PutUnreadable(StateName, _grainId, returnsETag: true);

        await AssertValuesAsync(1, 2, 3, 4, 5, 6);

        AssertSnapshot(6, 1, 2, 3, 4, 5, 6);
        Assert.Equal(1, SnapshotTestStorage.WriteCount(_grainId));
    }

    [Fact]
    public async Task Should_Not_Overwrite_A_Recent_Snapshot_After_A_Failed_Read()
    {
        await AppendAsync(1, 2, 3, 4, 5, 6);
        PutSnapshot(5, LedgerGrain.SnapshotVersion, 1, 2, 3, 4, 5);
        SnapshotTestStorage.FailNextRead(_grainId);

        await AssertValuesAsync(1, 2, 3, 4, 5, 6);

        Assert.Equal(0, SnapshotTestStorage.WriteCount(_grainId));
        await Ledger.AddAsync(7, 8, 9, 10);
        AssertSnapshot(10, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10);
    }

    [Theory]
    [InlineData(false, 6)]
    [InlineData(true, 5)]
    public async Task Should_Append_Events_Once_When_Saving_The_Snapshot_Fails(bool afterStoring, int expectedSnapshotVersion)
    {
        SnapshotTestStorage.FailNextWrite(_grainId, afterStoring);

        Assert.Equal(5, await Ledger.AddAsync(1, 2, 3, 4, 5));
        // The next append saves the snapshot, unless the failed save had reached storage after all.
        Assert.Equal(6, await Ledger.AddAsync(6));

        AssertSnapshot(expectedSnapshotVersion, [.. Enumerable.Range(1, expectedSnapshotVersion)]);
        Assert.Equal(1, SnapshotTestStorage.WriteCount(_grainId));
        var entries = await Storage.ReadAsync<LedgerEntryAdded>(LedgerGrain.GrainTypeName, _grainId, 0, 100);
        Assert.Equal([1, 2, 3, 4, 5, 6], entries.Select(entry => entry.Value));
    }

    [Fact]
    public async Task Should_Fail_To_Activate_When_Combined_With_Loading_Only_The_Most_Recent_Events()
    {
        var grain = fixture.Cluster.GrainFactory.GetGrain<IInvalidLedgerGrain>(Guid.NewGuid().ToString("N"));

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => grain.GetVersionAsync());

        Assert.Contains("[SnapshotEvery] and [LoadMostRecentEventsOnly]", exception.ToString());
    }
}
