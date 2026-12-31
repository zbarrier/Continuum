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
///     Tests for the staff dashboard's Shipped list: <c>Given</c> projects the events into the test RavenDB database with
///     <see cref="StaffDashboardProjection"/>, as the Subscriptions Worker does, and waits for the indexes; the tests then
///     query <see cref="IShippedOrdersGrain"/>. The database is shared, so each test checks only the orders it projects.
/// </summary>
public sealed class ShippedOrdersTests(OrdersCluster fixture) : IClassFixture<OrdersCluster>, IAsyncLifetime
{
    private static long _position;

    private StaffDashboardProjection _projection = null!;

    private IShippedOrdersGrain Grain => fixture.Cluster.Client.GetShippedOrdersGrain(TestData.TenantId);

    public async ValueTask InitializeAsync() => _projection = new StaffDashboardProjection(await RavenDBTestServer.GetStoreAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task OrderShipped_PutsTheOrderOnTheListWithWhenItShipped()
    {
        var orderId = NewOrderId();
        await Given(Shipped(Command1, orderId, TestData.At.AddMinutes(11), orderNumber: 610_830));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal(
            new ShippedOrder(orderId, 610_830, "Lakeview Credit Union", "48 Birch Hollow Rd, Asheville, NC 28803",
                TestData.At.AddMinutes(11)),
            await ListedAsync(orderId));
    }

    [Fact]
    public async Task OrderNumberAssigned_AfterTheOrderShips_GivesTheOrderItsNumber()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Shipped(Command1, orderId, TestData.At.AddMinutes(11)),
            AssignOrderNumberTestData.Assigned(Command1, orderId, 610_831, TestData.At.AddMinutes(12))
        ]);
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal(610_831, (await ListedAsync(orderId))?.OrderNumber);
    }

    [Fact]
    public async Task ReportDelivered_IsNotOnTheListUntilTheOrderShips()
    {
        var orderId = NewOrderId();
        await Given(Delivered(Command1, orderId));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Null(await ListedAsync(orderId));
    }

    [Fact]
    public async Task OrderShipped_AgainForTheSameOrder_KeepsWhenItFirstShipped()
    {
        var orderId = NewOrderId();
        await Given(Shipped(Command1, orderId, TestData.At.AddMinutes(11)));
        await Given(ShippingTestData.Shipped1(orderId, occurredAt: TestData.At.AddMinutes(20)));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal(TestData.At.AddMinutes(11), (await ListedAsync(orderId))?.ShippedAt);
    }

    [Fact]
    public async Task Orders_ListTheMostRecentlyShippedFirstWithTheirClientsNames()
    {
        var (shippedFirst, shippedLast) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Shipped(Command1, shippedFirst, TestData.At.AddMinutes(11), orderNumber: 610_832),
            .. Shipped(Command2, shippedLast, TestData.At.AddMinutes(12))
        ]);
        GivenSignedIn(RequestedByUsers.Specialist1);

        var page = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Equal(
        [
            new ShippedOrder(shippedLast, null, "Harbor National Bank", "715 Commerce Blvd, Greenville, SC 29601", TestData.At.AddMinutes(12)),
            new ShippedOrder(shippedFirst, 610_832, "Lakeview Credit Union", "48 Birch Hollow Rd, Asheville, NC 28803",
                TestData.At.AddMinutes(11))
        ], page.Orders.Where(order => order.OrderId == shippedFirst || order.OrderId == shippedLast));
    }

    [Fact]
    public async Task Orders_AreListedByWhenTheyShipped_WhateverTheirTimesOffset()
    {
        var (shippedLaterBehindUtc, shippedEarlierInUtc) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Shipped(Command1, shippedLaterBehindUtc, TestData.At.AddMinutes(30).ToOffset(TimeSpan.FromHours(-5))),
            .. Shipped(Command2, shippedEarlierInUtc, TestData.At.AddMinutes(10).ToUniversalTime())
        ]);
        GivenSignedIn(RequestedByUsers.Director1);

        var page = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Equal(
            [shippedLaterBehindUtc, shippedEarlierInUtc],
            page.Orders.Select(order => order.OrderId)
                .Where(orderId => orderId == shippedLaterBehindUtc || orderId == shippedEarlierInUtc));
    }

    [Fact]
    public async Task Orders_ArePaged()
    {
        await Given([.. Shipped(Command1, NewOrderId(), TestData.At.AddMinutes(11)), .. Shipped(Command2, NewOrderId(), TestData.At.AddMinutes(12))]);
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
        await Given(Shipped(Command1, otherTenantsOrder, TestData.At.AddMinutes(11)));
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

    /// <summary>Projects <paramref name="events"/> as the next batch of the test subscription and waits for the indexes.</summary>
    private async Task Given(params object[] events)
    {
        await _projection.ProjectAsync(new CheckpointKey("kurrentdb", nameof(ShippedOrdersTests), "0"),
            events.Select(evt => new ProjectedEvent((ulong)Interlocked.Increment(ref _position), evt)).ToArray());
        await RavenDBTestServer.WaitForIndexesAsync();
    }

    /// <summary>The order as the test tenant's list shows it, or null when it isn't on the list.</summary>
    private async Task<ShippedOrder?> ListedAsync(string orderId)
        => (await Grain.GetOrdersAsync(0, int.MaxValue)).Value.Orders.SingleOrDefault(order => order.OrderId == orderId);

    private static string NewOrderId() => TenantKey.Create(TestData.TenantId, Guid.NewGuid().ToString());

    /// <summary>
    ///     The events of a draft started with <paramref name="draft"/>, submitted, given <paramref name="orderNumber"/> when
    ///     there is one, worked by Director1 and Ridge Appraisal Group, up to the delivered report.
    /// </summary>
    private static object[] Delivered(StartOrderDraftCommand draft, string orderId, long? orderNumber = null)
    {
        object[] numbered = orderNumber is { } number
            ? [AssignOrderNumberTestData.Assigned(draft, orderId, number, TestData.At.AddMinutes(2))]
            : [];
        return
        [
            DraftStarted(draft, orderId, RequestedByUsers.ClientUser1, TestData.At),
            SubmitOrderTestData.Submitted(draft, orderId, RequestedByUsers.ClientUser1, TestData.At.AddMinutes(1)),
            .. numbered,
            AssignOrderTestData.OrderAssigned1(orderId, TestData.At.AddMinutes(3)),
            AcknowledgeOrderTestData.Acknowledged1(orderId, TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Submitted1(orderId, orderNumber, TestData.At.AddMinutes(5)),
            DescriptionOfWorkTestData.Approved(orderId, orderNumber: orderNumber, occurredAt: TestData.At.AddMinutes(6)),
            VendorAssignmentTestData.Assigned1(orderId, orderNumber, TestData.At.AddMinutes(7)),
            InspectionTestData.Scheduled1(orderId, TestData.At.AddMinutes(8)),
            InspectionTestData.Completed1(orderId, TestData.At.AddMinutes(9)),
            InspectionTestData.Delivered1(orderId, orderNumber, TestData.At.AddMinutes(10))
        ];
    }

    /// <summary>The events of <see cref="Delivered"/>, then Director1 ships the order at <paramref name="shippedAt"/>.</summary>
    private static object[] Shipped(StartOrderDraftCommand draft, string orderId, DateTimeOffset shippedAt, long? orderNumber = null)
        => [.. Delivered(draft, orderId, orderNumber), ShippingTestData.Shipped1(orderId, orderNumber, shippedAt)];

    /// <summary>Signs in <paramref name="user"/> for the rest of the test; Orleans Identity reads the user from the request context.</summary>
    private static void GivenSignedIn(ClaimsPrincipal user) => RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, user);
}
