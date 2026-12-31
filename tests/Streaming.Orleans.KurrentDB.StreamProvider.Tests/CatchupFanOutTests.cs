using System.Text.Json;

using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Diagnostics;
using Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests.Grains;

using KurrentDB.Client;

using Microsoft.Extensions.DependencyInjection;

using Orleans.TestingHost;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests;

/// <summary>
///     Verifies that a catch-up stream provider registered once reads every one of its KurrentDB databases.
/// </summary>
[Collection(ClusterCollection.Name)]
public class CatchupFanOutTests(ClusterFixture fixture)
{
    private const string EventTypeName = "Tests.ChatMessage";
    private const string SharedQueue = Constants.FanOutSharedConnection + "/" + KurrentDBStreams.All;
    private const string DedicatedQueue = Constants.FanOutDedicatedConnection + "/" + KurrentDBStreams.All;

    [Fact]
    public async Task Delivers_The_Events_Of_Every_Database_Once_With_Their_Source_Connection()
    {
        var sharedKey = Guid.NewGuid().ToString("N");
        var dedicatedKey = Guid.NewGuid().ToString("N");
        var shared = await SubscribeAsync(sharedKey);
        var dedicated = await SubscribeAsync(dedicatedKey);

        await AppendAsync(fixture.ConnectionString, sharedKey, "shared-0", "shared-1");
        await AppendAsync(fixture.SecondConnectionString, dedicatedKey, "dedicated-0", "dedicated-1", "dedicated-2");
        await WaitUntilAsync(async () => (await shared.GetReceived()).Length >= 2 && (await dedicated.GetReceived()).Length >= 3);
        // Gives a second subscription to the aliased database time to deliver its duplicates.
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        Assert.Equal(["shared-0", "shared-1"], (await shared.GetReceived()).Select(message => message.Text));
        Assert.Equal(["dedicated-0", "dedicated-1", "dedicated-2"], (await dedicated.GetReceived()).Select(message => message.Text));
        Assert.All(await shared.GetSourceConnections(), connection => Assert.Equal(Constants.FanOutSharedConnection, connection));
        Assert.All(await dedicated.GetSourceConnections(), connection => Assert.Equal(Constants.FanOutDedicatedConnection, connection));
    }

    [Fact]
    public async Task Reports_One_Receiver_Per_Database()
    {
        await WaitUntilAsync(() => Task.FromResult(GetStatuses().Count(status => status.State == KurrentDBQueueReceiverState.Running) == 2));

        var receivers = GetStatuses().OrderBy(status => status.QueueName, StringComparer.Ordinal).Select(status => (status.ConnectionName, status.QueueName));
        Assert.Equal([(Constants.FanOutDedicatedConnection, DedicatedQueue), (Constants.FanOutSharedConnection, SharedQueue)], receivers);
    }

    private List<KurrentDBQueueReceiverStatus> GetStatuses() => fixture.Cluster.Silos
        .Cast<InProcessSiloHandle>()
        .SelectMany(silo => silo.SiloHost.Services.GetRequiredService<KurrentDBQueueReceiverStatusRegistry>().Statuses)
        .Where(status => status.ProviderName == Constants.FanOutProviderName)
        .ToList();

    private async Task<ICollectorGrain> SubscribeAsync(string key)
    {
        var collector = fixture.Cluster.Client.GetGrain<ICollectorGrain>(Guid.NewGuid());
        await collector.Subscribe(StreamId.Create($"{Constants.FanOutProviderName}:{Constants.FanOutStreamPrefix}", key), Constants.FanOutProviderName);
        return collector;
    }

    private static async Task AppendAsync(string connectionString, string key, params string[] texts)
    {
        await using var client = new KurrentDBClient(KurrentDBClientSettings.Create(connectionString));
        var events = texts.Select(text => new EventData(Uuid.NewUuid(), EventTypeName,
            JsonSerializer.SerializeToUtf8Bytes(new ChatMessage("FanOut", text, DateTimeOffset.UtcNow), JsonSerializerOptions.Web)));
        await client.AppendToStreamAsync($"{Constants.FanOutStreamPrefix}-{key}", StreamState.NoStream, events, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (!await condition())
        {
            await Task.Delay(100, timeout.Token);
        }
    }
}
