using System.Text.Json;

using Continuum.EventSourcing.Orleans.KurrentDB.Tests.Cluster;
using Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream.Causes;
using Continuum.Events;
using Continuum.Orleans.Events;
using Continuum.Orleans.KurrentDB;

using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;

using Orleans.TestingHost;

namespace Continuum.EventSourcing.Orleans.KurrentDB.Tests.SingleStream;

/// <summary>
///     Tests for the correlation and causation IDs recorded on the events of a single grain. Multi-stream transactions are
///     covered by <see cref="MultiStream.MoneyTransferTests" />.
/// </summary>
[Collection(ClusterCollection.Name)]
public class EventCauseTests(ClusterFixture fixture)
{
    private readonly string _id = Guid.NewGuid().ToString("N");

    private IServiceProvider SiloServices => (fixture.Cluster.Primary as InProcessSiloHandle
        ?? throw new InvalidOperationException("The primary silo is not running in process.")).SiloHost.Services;

    private ICauseGrain Grain => fixture.Cluster.GrainFactory.GetGrain<ICauseGrain>(_id);

    private async Task<List<StoredEvent>> ReadAsync(string id)
    {
        var client = SiloServices.GetRequiredKeyedService<KurrentDBClient>("journaledGrainLog");
        var result = client.ReadStreamAsync(Direction.Forwards, $"{CauseGrain.GrainTypeName}-{id}", StreamPosition.Start,
            cancellationToken: TestContext.Current.CancellationToken);
        if (await result.ReadState == ReadState.StreamNotFound)
        {
            return [];
        }
        return await result.Select(e =>
        {
            var metadata = KurrentDBEventMetadataCodec.Read(e.Event.Metadata.Span);
            var value = JsonSerializer.Deserialize<CauseRecorded>(e.Event.Data.Span, JsonSerializerOptions.Web)!.Value;
            return new StoredEvent(value, metadata.CorrelationId, metadata.CausationId, metadata.TransactionId, e.Event.EventNumber.ToInt64());
        }).ToListAsync(TestContext.Current.CancellationToken);
    }

    private static CausedValue[] ThreeCausedValues() =>
    [
        new(1, new EventCause("process-1", "event-1")),
        new(2, new EventCause("process-2", "event-2")),
        new(3, new EventCause("process-3"))
    ];

    private static void AssertCausesMatch(CausedValue[] expected, IEnumerable<StoredEvent> stored)
        => Assert.Equal(expected.Select(v => (v.Value, (string?)v.Cause!.CorrelationId, v.Cause.CausationId)),
            stored.Select(e => (e.Value, e.CorrelationId, e.CausationId)));

    [Fact]
    public async Task Should_Begin_A_Process_For_Each_Command_And_Share_It_With_The_Grains_It_Calls()
    {
        var otherId = Guid.NewGuid().ToString("N");
        var other = fixture.Cluster.GrainFactory.GetGrain<ICauseGrain>(otherId);

        await Grain.RaiseHereAndAsync(other, 1);
        await Grain.RaiseHereAndAsync(other, 2);

        var stored = await ReadAsync(_id);
        Assert.Equal(2, stored.Count);
        Assert.All(stored, e => Assert.False(string.IsNullOrEmpty(e.CorrelationId)));
        Assert.All(stored, e => Assert.Null(e.CausationId));
        Assert.NotEqual(stored[0].CorrelationId, stored[1].CorrelationId);
        Assert.Equal(stored.Select(e => e.CorrelationId), (await ReadAsync(otherId)).Select(e => e.CorrelationId));
    }

    [Fact]
    public async Task Should_Record_The_Cause_Begun_By_The_Caller()
    {
        using (EventCauseContext.Begin(new EventCause("process", "event")))
        {
            await Grain.RaiseAsync(1);
            await Grain.ApplyAsync([new CausedValue(2)]);
        }

        Assert.Equal([("process", "event"), ("process", "event")], (await ReadAsync(_id)).Select(e => (e.CorrelationId, e.CausationId)));
    }

    [Fact]
    public async Task Should_Record_Each_Events_Own_Cause_In_One_Append()
    {
        var values = ThreeCausedValues();

        using (EventCauseContext.Begin(new EventCause("command", "command-event")))
        {
            await Grain.ApplyAsync([.. values, new CausedValue(4)]);
        }

        var stored = await ReadAsync(_id);
        AssertCausesMatch([.. values, new CausedValue(4, new EventCause("command", "command-event"))], stored);
        Assert.Single(stored.Select(e => e.TransactionId).Distinct());
    }

    // The adaptor can save events raised by different calls in one append, so each must keep the cause it was raised with.
    [Fact]
    public async Task Should_Keep_Each_Cause_When_Events_Raised_Apart_Are_Saved_Together()
    {
        var values = ThreeCausedValues();

        await Grain.RaiseTogetherAsync(values);

        var stored = await ReadAsync(_id);
        AssertCausesMatch(values, stored);
        Assert.Contains(stored.GroupBy(e => e.TransactionId), append => append.Count() > 1);
    }

    [Fact]
    public async Task Should_Keep_The_Cause_When_The_Append_Is_Retried()
    {
        await Grain.RaiseAsync(1);
        // The grain does not know about this event, so its next append conflicts and is retried.
        await SiloServices.GetRequiredService<ILogConsistentStorage>().AppendAsync(CauseGrain.GrainTypeName,
            GrainId.Create(CauseGrain.GrainTypeName, _id), [new CauseRecorded(2)], 1, Guid.NewGuid());

        using (EventCauseContext.Begin(new EventCause("process", "event")))
        {
            await Grain.RaiseAsync(3);
        }

        var stored = await ReadAsync(_id);
        Assert.Equal([1, 2, 3], stored.Select(e => e.Value));
        Assert.Equal((null, null), (stored[1].CorrelationId, stored[1].CausationId));
        Assert.Equal(("process", "event"), (stored[2].CorrelationId, stored[2].CausationId));
    }

    [Fact]
    public async Task Should_Begin_A_New_Process_For_A_Timer()
    {
        using (EventCauseContext.Begin(new EventCause("process", "event")))
        {
            await Grain.RaiseFromTimerAsync(1);
        }

        var stored = await ReadAsync(_id);
        for (var attempt = 0; attempt < 50 && stored.Count == 0; attempt++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            stored = await ReadAsync(_id);
        }

        var saved = Assert.Single(stored);
        Assert.False(string.IsNullOrEmpty(saved.CorrelationId));
        Assert.NotEqual("process", saved.CorrelationId);
        Assert.Null(saved.CausationId);
    }

    [Fact]
    public async Task Should_Not_Begin_A_Process_For_A_Read_Only_Call_But_Pass_On_The_Callers()
    {
        var cause = new EventCause("process", "event");

        Assert.Null(await Grain.GetCurrentCauseAsync());
        using (EventCauseContext.Begin(cause))
        {
            Assert.Equal(cause, await Grain.GetCurrentCauseAsync());
        }
    }

    [Fact]
    public async Task Should_Reject_Causes_That_Do_Not_Match_The_Entries()
    {
        var exception = await Assert.ThrowsAsync<ArgumentException>(() => SiloServices.GetRequiredService<ILogConsistentStorage>().AppendAsync(
            CauseGrain.GrainTypeName, GrainId.Create(CauseGrain.GrainTypeName, _id), [new CauseRecorded(1)], 0, Guid.NewGuid(), causes: []));

        Assert.Equal("causes", exception.ParamName);
    }

    private sealed record StoredEvent(int Value, string? CorrelationId, string? CausationId, Guid? TransactionId, long EventNumber);
}
