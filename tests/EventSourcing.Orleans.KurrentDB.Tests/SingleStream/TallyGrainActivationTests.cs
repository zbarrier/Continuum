using Continuum.EventSourcing.Orleans.KurrentDB.Tests.Cluster;
using Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Tallies;

using Microsoft.Extensions.DependencyInjection;

using Orleans.TestingHost;

namespace Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream;

/// <summary>
///     Tests for a grain with <see cref="Continuum.Orleans.Events.LoadMostRecentEventsOnlyAttribute"/>, which loads only
///     its <see cref="TallyGrain.MostRecentEventCount"/> (3) most recent events.
/// </summary>
[Collection(ClusterCollection.Name)]
public class TallyGrainActivationTests(ClusterFixture fixture)
{
    private ILogConsistentStorage Storage => (fixture.Cluster.Primary as InProcessSiloHandle
        ?? throw new InvalidOperationException("The primary silo is not running in process.")).SiloHost.Services.GetRequiredService<ILogConsistentStorage>();

    private ITallyGrain Tally(string id) => fixture.Cluster.ServiceProvider.GetRequiredService<IGrainFactory>().GetGrain<ITallyGrain>(id);

    private Task AppendAsync(string id, int expectedVersion, params int[] values)
        => Storage.AppendAsync(TallyGrain.GrainTypeName, GrainId.Create(TallyGrain.GrainTypeName, id),
            values.Select(value => new TallyAdded(value)).ToArray(), expectedVersion, Guid.NewGuid());

    [Fact]
    public async Task Should_Load_Only_The_Most_Recent_Events()
    {
        var id = Guid.NewGuid().ToString("N");
        await AppendAsync(id, 0, 1, 2, 3, 4, 5);

        var loaded = await Tally(id).GetAsync();

        Assert.Equal(5, loaded.Version);
        Assert.Equal([3, 4, 5], loaded.Values);
    }

    [Fact]
    public async Task Should_Append_At_The_Logs_Real_Version()
    {
        var id = Guid.NewGuid().ToString("N");
        await AppendAsync(id, 0, 1, 2, 3, 4, 5);

        Assert.Equal(6, await Tally(id).AddAsync(6));

        var loaded = await Tally(id).GetAsync();
        Assert.Equal([3, 4, 5, 6], loaded.Values);
        var (version, entries) = await Storage.ReadMostRecentAsync<TallyAdded>(TallyGrain.GrainTypeName, GrainId.Create(TallyGrain.GrainTypeName, id), 10);
        Assert.Equal(6, version);
        Assert.Equal([1, 2, 3, 4, 5, 6], entries.Select(entry => entry.Value));
    }

    [Fact]
    public async Task Should_Load_The_Whole_Log_When_It_Has_Fewer_Events_Than_The_Count()
    {
        var id = Guid.NewGuid().ToString("N");
        await AppendAsync(id, 0, 1, 2);

        var loaded = await Tally(id).GetAsync();

        Assert.Equal(2, loaded.Version);
        Assert.Equal([1, 2], loaded.Values);
    }

    [Fact]
    public async Task Should_Start_From_A_New_State_After_Reactivation()
    {
        var id = Guid.NewGuid().ToString("N");
        foreach (var value in new[] { 1, 2, 3, 4, 5 })
        {
            await Tally(id).AddAsync(value);
        }
        await Tally(id).DeactivateAsync();

        var loaded = await Tally(id).GetAsync();

        Assert.Equal(5, loaded.Version);
        Assert.Equal([3, 4, 5], loaded.Values);
    }
}
