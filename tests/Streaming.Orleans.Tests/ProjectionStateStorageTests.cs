using System.Numerics;

using Continuum.Orleans.Streams;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Runtime;
using Orleans.Serialization;

namespace Continuum.Streaming.Orleans.Tests;

/// <summary>
///     Verifies that projection state survives every serializer it can be stored with: the Orleans serializer used by
///     most grain storage, and the JSON serializers used by document stores such as RavenDB (Newtonsoft.Json).
/// </summary>
public class ProjectionStateStorageTests
{
    private const string SourceConnection = "store";
    private const string Topic = "counted";

    // Larger than any 64-bit position, so a serializer that narrows the sequence number would lose it.
    private static readonly BigInteger LargeSequence = BigInteger.Pow(2, 80) + 7;

    private static readonly IServiceProvider Services = new ServiceCollection().AddSerializer().BuildServiceProvider();

    [Fact]
    public Task Survives_The_Orleans_Serializer()
    {
        var serializer = Services.GetRequiredService<Serializer>();
        return AssertSurvivesAsync(state => serializer.Deserialize<NamesProjectionState>(serializer.SerializeToArray(state))!);
    }

    [Fact]
    public Task Survives_The_Orleans_Deep_Copier()
    {
        var copier = Services.GetRequiredService<DeepCopier>();
        return AssertSurvivesAsync(copier.Copy);
    }

    [Fact]
    public Task Survives_System_Text_Json()
        => AssertSurvivesAsync(state => System.Text.Json.JsonSerializer.Deserialize<NamesProjectionState>(
            System.Text.Json.JsonSerializer.Serialize(state))!);

    [Fact]
    public Task Survives_Newtonsoft_Json()
        => AssertSurvivesAsync(state => Newtonsoft.Json.JsonConvert.DeserializeObject<NamesProjectionState>(
            Newtonsoft.Json.JsonConvert.SerializeObject(state))!);

    private static async Task AssertSurvivesAsync(Func<NamesProjectionState, NamesProjectionState> roundTrip)
    {
        var state = new NamesProjectionState();
        await state.WhenAsync(Event("a", LargeSequence, subSequenceNumber: 3, partition: "0"));
        await state.WhenAsync(Event("b", 5, partition: "1"));
        state.AddSubscription(new StreamSubscriptionSource("provider", StreamId.Create(Topic, "key")));
        state.AddSubscription(new StreamSubscriptionSource("other", StreamId.Create(null, Guid.CreateVersion7())));

        var restored = roundTrip(state);

        Assert.Equal(["a", "b"], restored.Names);
        Assert.Equal(state.Subscriptions, restored.Subscriptions);
        Assert.Equal(2, restored.Watermarks.Count);
        Assert.True(restored.Watermarks.TryGet(SourceConnection, Topic, "0", out var large));
        Assert.Equal(new StreamedEventSequence(LargeSequence, 3), large);

        // The restored watermarks still skip redeliveries, and the handlers registered in the constructor still
        // apply new events.
        Assert.False(await restored.WhenAsync(Event("a", LargeSequence, subSequenceNumber: 3, partition: "0")));
        Assert.False(await restored.WhenAsync(Event("b", 5, partition: "1")));
        Assert.True(await restored.WhenAsync(Event("c", 6, partition: "1")));
        Assert.Equal(["a", "b", "c"], restored.Names);
    }

    private static StreamedEvent<object> Event(string name, BigInteger sequenceNumber, ulong subSequenceNumber = 0, string partition = "0")
        => new(
            Guid.CreateVersion7(),
            "Tests.Named",
            streamName: new StreamName($"{Topic}-1", Topic, null, "1"),
            streamVersion: 0,
            cursor: new StreamedEventCursor(SourceConnection, Topic, partition, sequenceNumber, subSequenceNumber),
            timestamp: DateTime.UtcNow,
            @event: name);
}

[GenerateSerializer]
public sealed class NamesProjectionState : HandlerProjectionState<NamesProjectionState>
{
    public NamesProjectionState()
    {
        On<string>((name, _) =>
        {
            Names.Add(name);
            return true;
        });
    }

    [Id(0)]
    public List<string> Names { get; set; } = [];
}
