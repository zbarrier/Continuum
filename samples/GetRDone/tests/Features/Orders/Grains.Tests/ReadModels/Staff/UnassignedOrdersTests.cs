using System.Security.Claims;

using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Tenancy;
using Continuum.Streaming;

using GetRDone.Orders.Abstractions.OrderAggregate;
using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Grains.Tests.Data;
using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.StaffDashboard;

using ManagedCode.Orleans.Identity.Core.Constants;

using static GetRDone.Orders.Grains.Tests.Data.StartOrderDraftTestData;

namespace GetRDone.Orders.Grains.Tests.ReadModels.Staff;

/// <summary>
///     Tests for the staff dashboard's Unassigned list: <c>Given</c> projects the events into the test RavenDB database with
///     <see cref="StaffDashboardProjection"/>, as the Subscriptions Worker does, and waits for the index; the tests then
///     query <see cref="IUnassignedOrdersGrain"/>. The database is shared, so each test checks only the orders it projects.
/// </summary>
public sealed class UnassignedOrdersTests(OrdersCluster fixture) : IClassFixture<OrdersCluster>, IAsyncLifetime
{
    private static long _position;

    private StaffDashboardProjection _projection = null!;

    private IUnassignedOrdersGrain Grain => fixture.Cluster.Client.GetUnassignedOrdersGrain(TestData.TenantId);

    public async ValueTask InitializeAsync() => _projection = new StaffDashboardProjection(await RavenDBTestServer.GetStoreAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task OrderNumberAssigned_PutsTheSubmittedOrderOnTheList()
    {
        var orderId = NewOrderId();
        await Given(Numbered(Command1, orderId, 610_700));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal(
            new UnassignedOrder(orderId, 610_700, "Lakeview Credit Union", "48 Birch Hollow Rd, Asheville, NC 28803",
                TestData.UniformResidentialAppraisal.FormTypeName),
            await ListedAsync(orderId));
    }

    [Fact]
    public async Task OrderSubmitted_IsNotOnTheListUntilItHasItsNumber()
    {
        var orderId = NewOrderId();
        await Given(
            DraftStarted(Command1, orderId, RequestedByUsers.ClientUser1, TestData.At),
            SubmitOrderTestData.Submitted(Command1, orderId, RequestedByUsers.ClientUser1, TestData.At.AddMinutes(1)));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Null(await ListedAsync(orderId));
    }

    [Fact]
    public async Task RequestAndPropertySaved_BeforeTheOrderIsOnTheList_ChangesWhatTheListShows()
    {
        var orderId = NewOrderId();
        await Given(
            DraftStarted(Command3, orderId, RequestedByUsers.ClientUser1, TestData.At),
            SaveRequestAndPropertyTestData.Saved(
                SaveRequestAndPropertyTestData.Command3 with { PropertyStreet = "11 Laurel Ridge Ct" },
                orderId, RequestedByUsers.ClientUser1, TestData.At.AddMinutes(1)),
            SubmitOrderTestData.Submitted(Command3, orderId, RequestedByUsers.ClientUser1, TestData.At.AddMinutes(2)),
            AssignOrderNumberTestData.Assigned(Command3, orderId, 610_701, TestData.At.AddMinutes(3)));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal("11 Laurel Ridge Ct, Black Mountain, NC 28711", (await ListedAsync(orderId))?.PropertyAddress);
    }

    [Fact]
    public async Task OrderAssigned_TakesTheOrderOffTheList()
    {
        var orderId = NewOrderId();
        await Given(Numbered(Command1, orderId, 610_702));
        await Given(AssignOrderTestData.OrderAssigned1(orderId, TestData.At.AddMinutes(5)));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Null(await ListedAsync(orderId));
    }

    [Fact]
    public async Task OrderAssigned_BeforeTheOrderHasItsNumber_KeepsItOffTheList()
    {
        var orderId = NewOrderId();
        await Given(
            DraftStarted(Command1, orderId, RequestedByUsers.ClientUser1, TestData.At),
            SubmitOrderTestData.Submitted(Command1, orderId, RequestedByUsers.ClientUser1, TestData.At.AddMinutes(1)),
            AssignOrderTestData.OrderAssigned1(orderId, TestData.At.AddMinutes(2)),
            AssignOrderNumberTestData.Assigned(Command1, orderId, 610_703, TestData.At.AddMinutes(3)));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Null(await ListedAsync(orderId));
    }

    [Fact]
    public async Task Orders_ListTheOldestOrdersFirstWithTheirClientsNames()
    {
        var (order1, order2, order3) = (NewOrderId(), NewOrderId(), NewOrderId());
        await Given(
        [
            .. Numbered(Command1, order1, 610_710),
            .. Numbered(Command2, order2, 610_711),
            .. Numbered(Command3, order3, 610_712)
        ]);
        GivenSignedIn(RequestedByUsers.Specialist1);

        var page = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Equal(
        [
            new UnassignedOrder(order1, 610_710, "Lakeview Credit Union", "48 Birch Hollow Rd, Asheville, NC 28803",
                TestData.UniformResidentialAppraisal.FormTypeName),
            new UnassignedOrder(order2, 610_711, "Harbor National Bank", "715 Commerce Blvd, Greenville, SC 29601",
                TestData.RestrictedAppraisal.FormTypeName),
            new UnassignedOrder(order3, 610_712, "Lakeview Credit Union", "9 Laurel Ridge Ct, Black Mountain, NC 28711",
                TestData.DesktopAppraisal.FormTypeName)
        ], page.Orders.Where(order => order.OrderId == order1 || order.OrderId == order2 || order.OrderId == order3));
    }

    [Fact]
    public async Task Orders_AreListedByOrderNumber_NotByWhenTheyWereProjected()
    {
        var (later, earlier) = (NewOrderId(), NewOrderId());
        await Given([.. Numbered(Command1, later, 610_721), .. Numbered(Command1, earlier, 610_720)]);
        GivenSignedIn(RequestedByUsers.Director1);

        var page = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Equal(
            [earlier, later],
            page.Orders.Select(order => order.OrderId).Where(orderId => orderId == later || orderId == earlier));
    }

    [Fact]
    public async Task Orders_ArePaged()
    {
        await Given([.. Numbered(Command1, NewOrderId(), 610_730), .. Numbered(Command2, NewOrderId(), 610_731)]);
        GivenSignedIn(RequestedByUsers.Director1);
        var all = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        var page = (await Grain.GetOrdersAsync(1, 1)).Value;

        Assert.Equal(all.Orders[1], Assert.Single(page.Orders));
        Assert.Equal(all.TotalCount, page.TotalCount);
        Assert.Equal(all.Orders.Length, page.TotalCount);
    }

    [Fact]
    public async Task Orders_OfOtherTenants_AreNotListed()
    {
        var otherTenantsOrder = TenantKey.Create(TestData.OtherTenantId, Guid.NewGuid().ToString());
        await Given(Numbered(Command1, otherTenantsOrder, 610_750));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Null(await ListedAsync(otherTenantsOrder));
    }

    [Fact]
    public async Task Orders_CanOnlyBeReadByTheStaff()
    {
        GivenSignedIn(RequestedByUsers.ClientUser1);

        var result = await Grain.GetOrdersAsync(0, 10);

        Assert.Equal(ErrorCodes.PermissionDenied, Assert.IsType<RequestError>(result.Error).Code);
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 0)]
    public async Task Orders_RejectAnInvalidPage(int skip, int take)
    {
        GivenSignedIn(RequestedByUsers.Director1);

        var result = await Grain.GetOrdersAsync(skip, take);

        Assert.Equal(ErrorCodes.InvalidArgument, Assert.IsType<RequestError>(result.Error).Code);
    }

    /// <summary>Projects <paramref name="events"/> as the next batch of the test subscription and waits for the index.</summary>
    private async Task Given(params object[] events)
    {
        await _projection.ProjectAsync(new CheckpointKey("kurrentdb", nameof(UnassignedOrdersTests), "0"),
            events.Select(evt => new ProjectedEvent((ulong)Interlocked.Increment(ref _position), evt)).ToArray());
        await RavenDBTestServer.WaitForIndexesAsync();
    }

    /// <summary>The order as the test tenant's list shows it, or null when it isn't on the list.</summary>
    private async Task<UnassignedOrder?> ListedAsync(string orderId)
        => (await Grain.GetOrdersAsync(0, int.MaxValue)).Value.Orders.SingleOrDefault(order => order.OrderId == orderId);

    private static string NewOrderId() => TenantKey.Create(TestData.TenantId, Guid.NewGuid().ToString());

    /// <summary>The events of a draft started with <paramref name="draft"/>, submitted and given <paramref name="orderNumber"/>.</summary>
    private static object[] Numbered(StartOrderDraftCommand draft, string orderId, long orderNumber) =>
    [
        DraftStarted(draft, orderId, RequestedByUsers.ClientUser1, TestData.At),
        SubmitOrderTestData.Submitted(draft, orderId, RequestedByUsers.ClientUser1, TestData.At.AddMinutes(1)),
        AssignOrderNumberTestData.Assigned(draft, orderId, orderNumber, TestData.At.AddMinutes(2))
    ];

    /// <summary>Signs in <paramref name="user"/> for the rest of the test; Orleans Identity reads the user from the request context.</summary>
    private static void GivenSignedIn(ClaimsPrincipal user) => RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, user);
}
