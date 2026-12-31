using System.Numerics;

namespace Continuum.Streaming.Orleans.KurrentDB.StreamProvider.Tests;

/// <summary>
/// Verifies <see cref="SubscriptionCheckpointStore{TPosition}" /> and <see cref="SubscriptionCheckpointGrain{TPosition}" />.
/// </summary>
[Collection(ClusterCollection.Name)]
public class SubscriptionCheckpointStoreTests
{
    private readonly ClusterFixture _fixture;

    public SubscriptionCheckpointStoreTests(ClusterFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Returns_Null_For_Unknown_Subscription()
    {
        var store = new SubscriptionCheckpointStore<ulong>(_fixture.Cluster.GrainFactory);

        Assert.Null(await store.GetLastCheckpointAsync(Key(Guid.NewGuid().ToString("N"), "0"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Distinguishes_A_Stored_Zero_From_No_Checkpoint()
    {
        var store = new SubscriptionCheckpointStore<ulong>(_fixture.Cluster.GrainFactory);
        var subscription = Guid.NewGuid().ToString("N");

        await store.StoreCheckpointAsync(Key(subscription, "0"), 0UL, TestContext.Current.CancellationToken);

        Assert.Equal(0UL, await store.GetLastCheckpointAsync(Key(subscription, "0"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Stores_Checkpoint_And_Ignores_Older_Positions()
    {
        var store = new SubscriptionCheckpointStore<ulong>(_fixture.Cluster.GrainFactory);
        var subscription = Guid.NewGuid().ToString("N");

        await store.StoreCheckpointAsync(Key(subscription, "0"), 10, TestContext.Current.CancellationToken);
        await store.StoreCheckpointAsync(Key(subscription, "0"), 5, TestContext.Current.CancellationToken);

        Assert.Equal(10UL, await store.GetLastCheckpointAsync(Key(subscription, "0"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Separates_Checkpoints_By_Partition()
    {
        var store = new SubscriptionCheckpointStore<ulong>(_fixture.Cluster.GrainFactory);
        var subscription = Guid.NewGuid().ToString("N");

        await store.StoreCheckpointAsync(Key(subscription, "0"), 7, TestContext.Current.CancellationToken);
        await store.StoreCheckpointAsync(Key(subscription, "1"), 3, TestContext.Current.CancellationToken);

        Assert.Equal(7UL, await store.GetLastCheckpointAsync(Key(subscription, "0"), TestContext.Current.CancellationToken));
        Assert.Equal(3UL, await store.GetLastCheckpointAsync(Key(subscription, "1"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Separates_Checkpoints_By_Source_Connection()
    {
        var store = new SubscriptionCheckpointStore<ulong>(_fixture.Cluster.GrainFactory);
        var subscription = Guid.NewGuid().ToString("N");
        var first = new CheckpointKey("tenant-1", subscription, "0");
        var second = new CheckpointKey("tenant-2", subscription, "0");

        await store.StoreCheckpointAsync(first, 10, TestContext.Current.CancellationToken);
        await store.StoreCheckpointAsync(second, 4, TestContext.Current.CancellationToken);

        Assert.Equal(10UL, await store.GetLastCheckpointAsync(first, TestContext.Current.CancellationToken));
        Assert.Equal(4UL, await store.GetLastCheckpointAsync(second, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Stores_BigInteger_Checkpoint()
    {
        var store = new SubscriptionCheckpointStore<BigInteger>(_fixture.Cluster.GrainFactory);
        var subscription = Guid.NewGuid().ToString("N");
        var position = BigInteger.Parse("123456789012345678901234567890");

        await store.StoreCheckpointAsync(Key(subscription, "0"), position, TestContext.Current.CancellationToken);
        await store.StoreCheckpointAsync(Key(subscription, "0"), 5, TestContext.Current.CancellationToken);

        Assert.Equal(position, await store.GetLastCheckpointAsync(Key(subscription, "0"), TestContext.Current.CancellationToken));
    }

    private static CheckpointKey Key(string subscriptionName, string partitionId) => new("kurrentdb", subscriptionName, partitionId);
}
