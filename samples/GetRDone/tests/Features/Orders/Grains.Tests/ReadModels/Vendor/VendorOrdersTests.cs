using System.Security.Claims;

using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Tenancy;
using Continuum.Streaming;

using GetRDone.Orders.Abstractions.OrderAggregate;
using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Grains.Tests.Data;
using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.VendorDashboard;

using ManagedCode.Orleans.Identity.Core.Constants;

using static GetRDone.Orders.Grains.Tests.Data.StartOrderDraftTestData;

namespace GetRDone.Orders.Grains.Tests.ReadModels.Vendor;

/// <summary>
///     Tests for the vendor dashboard's Orders list: <c>Given</c> projects the events into the test RavenDB database with
///     <see cref="VendorDashboardProjection"/>, as the Subscriptions Worker does, and waits for the indexes; the tests then
///     query <see cref="IVendorOrdersGrain"/>. The database is shared, so each test checks only the orders it projects.
/// </summary>
public sealed class VendorOrdersTests(OrdersCluster fixture) : IClassFixture<OrdersCluster>, IAsyncLifetime
{
    private const string PropertyAddress = "48 Birch Hollow Rd, Asheville, NC 28803";

    private static long _position;

    private VendorDashboardProjection _projection = null!;

    private IVendorOrdersGrain Grain => fixture.Cluster.Client.GetVendorOrdersGrain(TestData.TenantId);

    public async ValueTask InitializeAsync() => _projection = new VendorDashboardProjection(await RavenDBTestServer.GetStoreAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task VendorAssigned_PutsTheOrderOnTheListWithItsVendor()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Submitted(orderId),
            AssignOrderNumberTestData.Assigned(Command1, orderId, 610_960, TestData.At.AddMinutes(2)),
            VendorAssignmentTestData.Assigned1(orderId, 610_960, TestData.At.AddMinutes(3))
        ]);
        GivenSignedIn(RequestedByUsers.VendorUser1);

        Assert.Equal(
            new VendorOrder(orderId, 610_960, PropertyAddress, TestData.UniformResidentialAppraisal.FormTypeName,
                VendorOrderStatus.Assigned, VendorAssignmentTestData.VendorDueDate),
            await ListedAsync(orderId));
    }

    [Fact]
    public async Task OrderSubmitted_IsNotOnTheListUntilItIsAssignedToAVendor()
    {
        var orderId = NewOrderId();
        await Given([.. Submitted(orderId), AssignOrderNumberTestData.Assigned(Command1, orderId, 610_962, TestData.At.AddMinutes(2))]);
        GivenSignedIn(RequestedByUsers.VendorUser1);

        Assert.Null(await ListedAsync(orderId));
    }

    [Fact]
    public async Task OrderNumberAssigned_AfterTheVendorIsAssigned_GivesTheOrderItsNumber()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Submitted(orderId),
            VendorAssignmentTestData.Assigned1(orderId, occurredAt: TestData.At.AddMinutes(2)),
            AssignOrderNumberTestData.Assigned(Command1, orderId, 610_961, TestData.At.AddMinutes(3))
        ]);
        GivenSignedIn(RequestedByUsers.VendorUser1);

        Assert.Equal(610_961, (await ListedAsync(orderId))?.OrderNumber);
    }

    [Fact]
    public async Task VendorAssigned_Again_KeepsTheFirstVendorAndDueDate()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Submitted(orderId),
            Assigned(orderId, TestData.RidgeAppraisalGroupVendorId, new DateOnly(2099, 12, 10)),
            Assigned(orderId, TestData.CedarPointAppraisalsVendorId, new DateOnly(2099, 12, 20))
        ]);
        GivenSignedIn(RequestedByUsers.VendorUser1);

        Assert.Equal(new DateOnly(2099, 12, 10), (await ListedAsync(orderId))?.VendorDueDate);
    }

    [Fact]
    public async Task VendorsWork_MovesTheOrderThroughItsStatuses()
    {
        var (scheduledOrder, completedOrder, deliveredOrder) = (NewOrderId(), NewOrderId(), NewOrderId());
        await Given(
        [
            .. Submitted(scheduledOrder),
            VendorAssignmentTestData.Assigned1(scheduledOrder, occurredAt: TestData.At.AddMinutes(2)),
            InspectionTestData.Scheduled1(scheduledOrder, TestData.At.AddMinutes(3)),
            .. Submitted(completedOrder),
            VendorAssignmentTestData.Assigned1(completedOrder, occurredAt: TestData.At.AddMinutes(2)),
            InspectionTestData.Scheduled1(completedOrder, TestData.At.AddMinutes(3)),
            InspectionTestData.Completed1(completedOrder, TestData.At.AddMinutes(4)),
            .. Submitted(deliveredOrder),
            VendorAssignmentTestData.Assigned1(deliveredOrder, occurredAt: TestData.At.AddMinutes(2)),
            InspectionTestData.Scheduled1(deliveredOrder, TestData.At.AddMinutes(3)),
            InspectionTestData.Completed1(deliveredOrder, TestData.At.AddMinutes(4)),
            InspectionTestData.Delivered1(deliveredOrder, occurredAt: TestData.At.AddMinutes(5))
        ]);
        GivenSignedIn(RequestedByUsers.VendorUser1);

        Assert.Equal(VendorOrderStatus.InspectionScheduled, (await ListedAsync(scheduledOrder))?.Status);
        Assert.Equal(VendorOrderStatus.InspectionCompleted, (await ListedAsync(completedOrder))?.Status);
        Assert.Equal(VendorOrderStatus.ReportDelivered, (await ListedAsync(deliveredOrder))?.Status);
    }

    [Fact]
    public async Task OrderShipped_KeepsTheOrderOnTheListAsDelivered()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Submitted(orderId),
            VendorAssignmentTestData.Assigned1(orderId, occurredAt: TestData.At.AddMinutes(2)),
            InspectionTestData.Scheduled1(orderId, TestData.At.AddMinutes(3)),
            InspectionTestData.Completed1(orderId, TestData.At.AddMinutes(4)),
            InspectionTestData.Delivered1(orderId, occurredAt: TestData.At.AddMinutes(5)),
            ShippingTestData.Shipped1(orderId, occurredAt: TestData.At.AddMinutes(6))
        ]);
        GivenSignedIn(RequestedByUsers.VendorUser1);

        Assert.Equal(VendorOrderStatus.ReportDelivered, (await ListedAsync(orderId))?.Status);
    }

    [Fact]
    public async Task Orders_ListOnlyTheSignedInUsersVendorsOrdersDueFirstFirst()
    {
        var (laterOrder, soonerOrder, otherVendorOrder) = (NewOrderId(), NewOrderId(), NewOrderId());
        await Given(
        [
            .. Submitted(laterOrder),
            Assigned(laterOrder, TestData.RidgeAppraisalGroupVendorId, new DateOnly(2099, 12, 20)),
            .. Submitted(soonerOrder),
            Assigned(soonerOrder, TestData.RidgeAppraisalGroupVendorId, new DateOnly(2099, 12, 10)),
            .. Submitted(otherVendorOrder),
            Assigned(otherVendorOrder, TestData.CedarPointAppraisalsVendorId, new DateOnly(2099, 12, 1))
        ]);
        GivenSignedIn(RequestedByUsers.VendorUser1);

        var page = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Equal(
        [
            new VendorOrder(soonerOrder, null, PropertyAddress, TestData.UniformResidentialAppraisal.FormTypeName,
                VendorOrderStatus.Assigned, new DateOnly(2099, 12, 10)),
            new VendorOrder(laterOrder, null, PropertyAddress, TestData.UniformResidentialAppraisal.FormTypeName,
                VendorOrderStatus.Assigned, new DateOnly(2099, 12, 20))
        ], page.Orders.Where(order => order.OrderId == laterOrder || order.OrderId == soonerOrder || order.OrderId == otherVendorOrder));
    }

    [Fact]
    public async Task Orders_DueTheSameDay_ListTheOrdersWithANumberFirst()
    {
        var (notNumbered, numbered) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Submitted(notNumbered),
            Assigned(notNumbered, TestData.RidgeAppraisalGroupVendorId, new DateOnly(2099, 11, 10)),
            .. Submitted(numbered),
            AssignOrderNumberTestData.Assigned(Command1, numbered, 610_963, TestData.At.AddMinutes(2)),
            Assigned(numbered, TestData.RidgeAppraisalGroupVendorId, new DateOnly(2099, 11, 10))
        ]);
        GivenSignedIn(RequestedByUsers.VendorUser1);

        var page = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Equal(
            [numbered, notNumbered],
            page.Orders.Select(order => order.OrderId).Where(orderId => orderId == numbered || orderId == notNumbered));
    }

    [Fact]
    public async Task Orders_ShowAnotherVendorsUsersOnlyItsOrders()
    {
        var (ridgeOrder, cedarPointOrder) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Submitted(ridgeOrder),
            Assigned(ridgeOrder, TestData.RidgeAppraisalGroupVendorId, new DateOnly(2099, 12, 10)),
            .. Submitted(cedarPointOrder),
            Assigned(cedarPointOrder, TestData.CedarPointAppraisalsVendorId, new DateOnly(2099, 12, 10))
        ]);
        GivenSignedIn(RequestedByUsers.OtherVendorUser1);

        var page = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Contains(page.Orders, order => order.OrderId == cedarPointOrder);
        Assert.DoesNotContain(page.Orders, order => order.OrderId == ridgeOrder);
    }

    [Fact]
    public async Task Orders_ArePaged()
    {
        var (order1, order2) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Submitted(order1),
            VendorAssignmentTestData.Assigned1(order1, occurredAt: TestData.At.AddMinutes(2)),
            .. Submitted(order2),
            VendorAssignmentTestData.Assigned1(order2, occurredAt: TestData.At.AddMinutes(2))
        ]);
        GivenSignedIn(RequestedByUsers.VendorUser1);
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
        await Given([.. Submitted(otherTenantsOrder), VendorAssignmentTestData.Assigned1(otherTenantsOrder, occurredAt: TestData.At.AddMinutes(2))]);
        GivenSignedIn(RequestedByUsers.VendorUser1);

        Assert.Null(await ListedAsync(otherTenantsOrder));
    }

    [Theory]
    [InlineData(nameof(RequestedByUsers.Director1))]
    [InlineData(nameof(RequestedByUsers.ClientUser1))]
    public async Task Orders_CanOnlyBeReadByVendorUsers(string userName)
    {
        GivenSignedIn(userName == nameof(RequestedByUsers.Director1) ? RequestedByUsers.Director1 : RequestedByUsers.ClientUser1);

        var result = await Grain.GetOrdersAsync(0, 10);

        Assert.Equal(ErrorCodes.PermissionDenied, Assert.IsType<RequestError>(result.Error).Code);
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 0)]
    public async Task Orders_RejectAnInvalidPage(int skip, int take)
    {
        GivenSignedIn(RequestedByUsers.VendorUser1);

        var result = await Grain.GetOrdersAsync(skip, take);

        Assert.Equal(ErrorCodes.InvalidArgument, Assert.IsType<RequestError>(result.Error).Code);
    }

    /// <summary>Projects <paramref name="events"/> as the next batch of the test subscription and waits for the indexes.</summary>
    private async Task Given(params object[] events)
    {
        await _projection.ProjectAsync(new CheckpointKey("kurrentdb", nameof(VendorOrdersTests), "0"),
            events.Select(evt => new ProjectedEvent((ulong)Interlocked.Increment(ref _position), evt)).ToArray());
        await RavenDBTestServer.WaitForIndexesAsync();
    }

    /// <summary>The order as the signed-in vendor user's list shows it, or null when it isn't on the list.</summary>
    private async Task<VendorOrder?> ListedAsync(string orderId)
        => (await Grain.GetOrdersAsync(0, int.MaxValue)).Value.Orders.SingleOrDefault(order => order.OrderId == orderId);

    private static string NewOrderId() => TenantKey.Create(TestData.TenantId, Guid.NewGuid().ToString());

    /// <summary>The events of a draft started with <c>Command1</c> and submitted.</summary>
    private static object[] Submitted(string orderId) =>
    [
        DraftStarted(Command1, orderId, RequestedByUsers.ClientUser1, TestData.At),
        SubmitOrderTestData.Submitted(Command1, orderId, RequestedByUsers.ClientUser1, TestData.At.AddMinutes(1))
    ];

    /// <summary>The order assigned to <paramref name="vendorId"/>, due on <paramref name="vendorDueDate"/>.</summary>
    private static VendorAssigned Assigned(string orderId, string vendorId, DateOnly vendorDueDate)
    {
        var assigned = VendorAssignmentTestData.Assigned1(orderId, occurredAt: TestData.At.AddMinutes(2));
        return new VendorAssigned
        {
            OrderId = assigned.OrderId,
            VendorId = vendorId,
            VendorFee = assigned.VendorFee,
            VendorDueDate = vendorDueDate,
            ServiceFee = assigned.ServiceFee,
            DueDate = vendorDueDate.AddDays(3),
            DescriptionOfWorkId = assigned.DescriptionOfWorkId,
            DescriptionOfWorkVersion = assigned.DescriptionOfWorkVersion,
            OrderNumber = assigned.OrderNumber,
            InitiatedBy = assigned.InitiatedBy,
            OccurredAt = assigned.OccurredAt
        };
    }

    /// <summary>Signs in <paramref name="user"/> for the rest of the test; Orleans Identity reads the user from the request context.</summary>
    private static void GivenSignedIn(ClaimsPrincipal user) => RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, user);
}
