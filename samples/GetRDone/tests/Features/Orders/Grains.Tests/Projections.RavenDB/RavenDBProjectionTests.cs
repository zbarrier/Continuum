using Continuum.Orleans.Tenancy;
using Continuum.Streaming;

using GetRDone.Orders.Grains.Tests.Data;
using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.StaffDashboard;

using Raven.Client.Documents;

using static GetRDone.Orders.Grains.Tests.Data.StartOrderDraftTestData;

namespace GetRDone.Orders.Grains.Tests.Projections.RavenDB;

/// <summary>
///     Tests for how <see cref="RavenDBProjection"/> saves a batch with its checkpoint, and for the
///     <see cref="RavenDBCheckpointStore"/> its subscription reads that checkpoint with. Each test uses its own subscription
///     name, and its orders are in a tenant of their own, so they never show on the test tenant's lists.
/// </summary>
public sealed class RavenDBProjectionTests : IAsyncLifetime
{
    private const string TenantId = "projections";

    private readonly string _subscriptionName = $"test-{Guid.NewGuid():N}";
    private IDocumentStore _store = null!;
    private StaffDashboardProjection _projection = null!;
    private RavenDBCheckpointStore _checkpoints = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _store = await RavenDBTestServer.GetStoreAsync();
        _projection = new StaffDashboardProjection(_store);
        _checkpoints = new RavenDBCheckpointStore(_store);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ProjectAsync_SavesTheBatchsCheckpointWithItsDocuments()
    {
        var orderId = NewOrderId();

        await _projection.ProjectAsync(Key(_subscriptionName, "0"),
        [
            new ProjectedEvent(10, DraftStarted(Command1, orderId, RequestedByUsers.ClientUser1, TestData.At)),
            new ProjectedEvent(12, AssignOrderNumberTestData.Assigned(Command1, orderId, 610_800, TestData.At.AddMinutes(1)))
        ], Ct);

        Assert.Equal(610_800, (await LoadAsync(orderId))?.OrderNumber);
        Assert.Equal(12UL, await _checkpoints.GetLastCheckpointAsync(Key(_subscriptionName, "0"), Ct));
    }

    [Fact]
    public async Task ProjectAsync_SkipsTheEventsAtOrBeforeTheCheckpoint()
    {
        var orderId = NewOrderId();
        await _projection.ProjectAsync(Key(_subscriptionName, "0"),
        [
            new ProjectedEvent(10, DraftStarted(Command1, orderId, RequestedByUsers.ClientUser1, TestData.At)),
            new ProjectedEvent(12, AssignOrderNumberTestData.Assigned(Command1, orderId, 610_801, TestData.At.AddMinutes(1)))
        ], Ct);

        await _projection.ProjectAsync(Key(_subscriptionName, "0"),
        [
            new ProjectedEvent(12, AssignOrderTestData.OrderAssigned1(orderId, TestData.At.AddMinutes(2))),
            new ProjectedEvent(13, AssignOrderNumberTestData.Assigned(Command1, orderId, 610_802, TestData.At.AddMinutes(3)))
        ], Ct);

        var order = await LoadAsync(orderId);
        Assert.Null(order?.AssignedToUserId);
        Assert.Equal(610_802, order?.OrderNumber);
        Assert.Equal(13UL, await _checkpoints.GetLastCheckpointAsync(Key(_subscriptionName, "0"), Ct));
    }

    [Fact]
    public async Task ProjectAsync_KeepsEachPartitionsCheckpointApart()
    {
        await _projection.ProjectAsync(Key(_subscriptionName, "0"),
            [new ProjectedEvent(10, DraftStarted(Command1, NewOrderId(), RequestedByUsers.ClientUser1, TestData.At))], Ct);

        Assert.Null(await _checkpoints.GetLastCheckpointAsync(Key(_subscriptionName, "1"), Ct));
    }

    [Fact]
    public async Task GetLastCheckpointAsync_IsNullBeforeAnythingIsSaved()
        => Assert.Null(await _checkpoints.GetLastCheckpointAsync(Key(_subscriptionName, "0"), Ct));

    [Fact]
    public async Task StoreCheckpointAsync_OnlyMovesTheCheckpointForward()
    {
        await _checkpoints.StoreCheckpointAsync(Key(_subscriptionName, "0"), 20, Ct);
        await _checkpoints.StoreCheckpointAsync(Key(_subscriptionName, "0"), 15, Ct);
        Assert.Equal(20UL, await _checkpoints.GetLastCheckpointAsync(Key(_subscriptionName, "0"), Ct));

        await _checkpoints.StoreCheckpointAsync(Key(_subscriptionName, "0"), 25, Ct);
        Assert.Equal(25UL, await _checkpoints.GetLastCheckpointAsync(Key(_subscriptionName, "0"), Ct));
    }

    [Fact]
    public async Task StoreCheckpointAsync_MovesTheProjectionsCheckpointPastEventsItNeverProjected()
    {
        var orderId = NewOrderId();
        await _projection.ProjectAsync(Key(_subscriptionName, "0"),
            [new ProjectedEvent(10, DraftStarted(Command1, orderId, RequestedByUsers.ClientUser1, TestData.At))], Ct);

        await _checkpoints.StoreCheckpointAsync(Key(_subscriptionName, "0"), 30, Ct);
        await _projection.ProjectAsync(Key(_subscriptionName, "0"),
            [new ProjectedEvent(30, AssignOrderNumberTestData.Assigned(Command1, orderId, 610_803, TestData.At.AddMinutes(1)))], Ct);

        Assert.Null((await LoadAsync(orderId))?.OrderNumber);
        Assert.Equal(30UL, await _checkpoints.GetLastCheckpointAsync(Key(_subscriptionName, "0"), Ct));
    }

    [Fact]
    public async Task Checkpoints_KeepTheFullRangeOfPositions()
    {
        await _checkpoints.StoreCheckpointAsync(Key(_subscriptionName, "0"), ulong.MaxValue - 1, Ct);

        Assert.Equal(ulong.MaxValue - 1, await _checkpoints.GetLastCheckpointAsync(Key(_subscriptionName, "0"), Ct));
    }

    private async Task<StaffDashboardOrder?> LoadAsync(string orderId)
    {
        using var session = _store.OpenAsyncSession();
        return await session.LoadAsync<StaffDashboardOrder>(StaffDashboardOrder.IdFor(orderId), Ct);
    }

    private static string NewOrderId() => TenantKey.Create(TenantId, Guid.NewGuid().ToString());

    private static CheckpointKey Key(string subscriptionName, string partitionId) => new("kurrentdb", subscriptionName, partitionId);
}
