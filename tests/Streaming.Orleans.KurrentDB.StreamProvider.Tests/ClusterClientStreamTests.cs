using System.Collections.Concurrent;

using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Diagnostics;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests.Grains;

using Microsoft.Extensions.DependencyInjection;

using Orleans.Streams;
using Orleans.TestingHost;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests;

/// <summary>
///     Verifies that a cluster client can write to and subscribe to a persistent subscription stream provider.
/// </summary>
[Collection(ClusterCollection.Name)]
public class ClusterClientStreamTests(ClusterFixture fixture)
{
    [Fact]
    public async Task A_Grain_Receives_The_Events_A_Client_Writes()
    {
        await WaitForReceiverAsync();
        var key = Guid.NewGuid().ToString("N");
        var collector = fixture.Cluster.Client.GetGrain<ICollectorGrain>(Guid.NewGuid());
        await collector.Subscribe(DeliveredStreamId(key), Constants.StreamProviderName);

        await WriteAsync(key, "from-client");

        await WaitUntilAsync(async () => (await collector.GetReceived()).Length > 0);
        Assert.Equal("from-client", Assert.Single(await collector.GetReceived()).Text);
    }

    [Fact]
    public async Task A_Client_Receives_The_Events_Of_A_Stream_It_Subscribes_To()
    {
        await WaitForReceiverAsync();
        var key = Guid.NewGuid().ToString("N");
        var received = new ConcurrentQueue<object>();
        var subscription = await ClientStreamProvider.GetStream<IStreamedEvent<object>>(DeliveredStreamId(key)).SubscribeAsync((streamedEvent, _) =>
        {
            received.Enqueue(streamedEvent.Event);
            return Task.CompletedTask;
        });

        await WriteAsync(key, "to-client");

        await WaitUntilAsync(() => Task.FromResult(!received.IsEmpty));
        await subscription.UnsubscribeAsync();
        Assert.Equal("to-client", Assert.IsType<ChatMessage>(Assert.Single(received)).Text);
    }

    private IStreamProvider ClientStreamProvider => fixture.Cluster.Client.GetStreamProvider(Constants.StreamProviderName);

    private static StreamId DeliveredStreamId(string key) => StreamId.Create($"{Constants.StreamProviderName}:{Constants.ChatNamespace}", key);

    private Task WriteAsync(string key, string text)
        => ClientStreamProvider.GetStream<ChatMessage>(StreamId.Create(Constants.ChatNamespace, key)).OnNextAsync(new ChatMessage("Client", text, DateTimeOffset.UtcNow));

    // The persistent subscription starts from now, so events written before it exists are never delivered.
    private Task WaitForReceiverAsync() => WaitUntilAsync(() => Task.FromResult(fixture.Cluster.Silos
        .Cast<InProcessSiloHandle>()
        .SelectMany(silo => silo.SiloHost.Services.GetRequiredService<KurrentDBQueueReceiverStatusRegistry>().Statuses)
        .Any(status => status.ProviderName == Constants.StreamProviderName && status.State == KurrentDBQueueReceiverState.Running)));

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (!await condition())
        {
            await Task.Delay(100, timeout.Token);
        }
    }
}
