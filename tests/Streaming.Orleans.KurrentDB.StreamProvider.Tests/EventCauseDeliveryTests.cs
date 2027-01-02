using System.Text.Json;

using Continuum.Events;
using Continuum.Orleans.Events;
using Continuum.Orleans.KurrentDB;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests.Grains;

using KurrentDB.Client;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests;

/// <summary>
///     Verifies that the events of a business process stay linked when each step reacts to an event of the one before.
/// </summary>
[Collection(ClusterCollection.Name)]
public class EventCauseDeliveryTests(ClusterFixture fixture)
{
    private readonly KurrentDBClient _client = new(KurrentDBClientSettings.Create(fixture.ConnectionString));

    [Fact]
    public async Task Links_Every_Step_Of_Each_Process_When_The_Steps_In_Between_Are_Saved_As_One_Batch()
    {
        var orderIds = new[] { Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N") };
        var numberId = Guid.NewGuid().ToString("N");
        var submitted = new List<StoredStep>();
        foreach (var orderId in orderIds)
        {
            await fixture.Cluster.Client.GetGrain<IProcessOrderGrain>(orderId).SubmitAsync();
            submitted.Add(Assert.Single(await ReadStepsAsync(Constants.ProcessOrderStreamPrefix, orderId)));
        }

        // Stands in for an automation that handles the submitted events as one batch.
        await fixture.Cluster.Client.GetGrain<IProcessNumberGrain>(numberId).IssueAsync(
            [.. submitted.Select(step => new ProcessNumberRequest(step.OrderId, new EventCause(step.CorrelationId!, step.EventId)))]);

        var issued = await ReadStepsAsync(Constants.ProcessNumberStreamPrefix, numberId);
        Assert.Equal(2, issued.Count);
        Assert.Single(issued.Select(step => step.TransactionId).Distinct());
        Assert.NotEqual(submitted[0].CorrelationId, submitted[1].CorrelationId);
        for (var i = 0; i < orderIds.Length; i++)
        {
            var assigned = await WaitForAssignedAsync(orderIds[i]);

            Assert.Null(submitted[i].CausationId);
            Assert.Equal(submitted[i].EventId, issued[i].CausationId);
            Assert.Equal(issued[i].EventId, assigned.CausationId);
            Assert.NotNull(submitted[i].CorrelationId);
            Assert.Equal(submitted[i].CorrelationId, issued[i].CorrelationId);
            Assert.Equal(submitted[i].CorrelationId, assigned.CorrelationId);
        }
    }

    [Fact]
    public async Task Records_The_Cause_On_Events_Published_To_A_Stream()
    {
        var channelId = Guid.NewGuid();
        var channel = fixture.Cluster.Client.GetGrain<IChannelGrain>(channelId);

        await channel.SendMessage(new ChatMessage("Ada", "a command", DateTimeOffset.UtcNow));
        using (EventCauseContext.Begin(new EventCause("process", "event")))
        {
            await channel.SendMessage(new ChatMessage("Ada", "a reaction", DateTimeOffset.UtcNow));
        }

        var streamId = StreamId.Create(Constants.ChatNamespace, channelId).ToString();
        var published = await _client.ReadAllAsync(Direction.Forwards, Position.Start, cancellationToken: TestContext.Current.CancellationToken)
            .Where(e => e.Event.EventType == "Tests.ChatMessage")
            .Select(e => KurrentDBEventMetadataCodec.Read(e.Event.Metadata.Span))
            .Where(metadata => metadata.GetValueOrDefault(KurrentDBEventMetadataCodec.OrleansStreamIdName) == streamId)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, published.Count);
        Assert.False(string.IsNullOrEmpty(published[0].CorrelationId));
        Assert.Null(published[0].CausationId);
        Assert.Equal(("process", "event"), (published[1].CorrelationId, published[1].CausationId));
    }

    private async Task<StoredStep> WaitForAssignedAsync(string orderId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            var steps = await ReadStepsAsync(Constants.ProcessOrderStreamPrefix, orderId);
            if (steps.Count > 1 || DateTime.UtcNow > deadline)
            {
                return Assert.Single(steps, step => step.Name == ProcessStep.Assigned);
            }
            await Task.Delay(250, TestContext.Current.CancellationToken);
        }
    }

    private Task<List<StoredStep>> ReadStepsAsync(string grainType, string key)
        => _client.ReadStreamAsync(Direction.Forwards, $"{grainType}-{key}", StreamPosition.Start, cancellationToken: TestContext.Current.CancellationToken)
            .Select(e =>
            {
                var step = JsonSerializer.Deserialize<ProcessStep>(e.Event.Data.Span, JsonSerializerOptions.Web)!;
                var metadata = KurrentDBEventMetadataCodec.Read(e.Event.Metadata.Span);
                return new StoredStep(step.Name, step.OrderId, e.Event.EventId.ToString(), metadata.CorrelationId, metadata.CausationId, metadata.TransactionId);
            })
            .ToListAsync(TestContext.Current.CancellationToken).AsTask();

    private sealed record StoredStep(string Name, string OrderId, string EventId, string? CorrelationId, string? CausationId, Guid? TransactionId);
}
