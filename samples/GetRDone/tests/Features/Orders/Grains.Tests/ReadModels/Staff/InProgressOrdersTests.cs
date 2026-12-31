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
///     Tests for the staff dashboard's In progress list: <c>Given</c> projects the events into the test RavenDB database with
///     <see cref="StaffDashboardProjection"/>, as the Subscriptions Worker does, and waits for the indexes; the tests then
///     query <see cref="IInProgressOrdersGrain"/>. The database is shared, so each test checks only the orders it projects.
/// </summary>
public sealed class InProgressOrdersTests(OrdersCluster fixture) : IClassFixture<OrdersCluster>, IAsyncLifetime
{
    private static readonly string Director1Id = RequestedByUsers.Director1.GetTenantUserId();

    private static long _position;

    private StaffDashboardProjection _projection = null!;

    private IInProgressOrdersGrain Grain => fixture.Cluster.Client.GetInProgressOrdersGrain(TestData.TenantId);

    public async ValueTask InitializeAsync() => _projection = new StaffDashboardProjection(await RavenDBTestServer.GetStoreAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task OrderAssigned_PutsTheOrderOnTheListWithItsNumberAndAssignee()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Submitted(Command1, orderId),
            AssignOrderNumberTestData.Assigned(Command1, orderId, 610_800, TestData.At.AddMinutes(2)),
            AssignOrderTestData.OrderAssigned1(orderId, TestData.At.AddMinutes(3))
        ]);
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal(
            new InProgressOrder(orderId, 610_800, "Lakeview Credit Union", "48 Birch Hollow Rd, Asheville, NC 28803",
                Director1Id, "Tommy Jones", StaffOrderStatus.Assigned, DueDate: null),
            await ListedAsync(orderId));
    }

    [Fact]
    public async Task OrderNumberAssigned_AfterTheOrderIsAssigned_GivesTheOrderItsNumber()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Submitted(Command1, orderId),
            AssignOrderTestData.OrderAssigned1(orderId, TestData.At.AddMinutes(2)),
            AssignOrderNumberTestData.Assigned(Command1, orderId, 610_801, TestData.At.AddMinutes(3))
        ]);
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal(610_801, (await ListedAsync(orderId))?.OrderNumber);
    }

    [Fact]
    public async Task OrderSubmitted_IsNotOnTheListUntilItIsAssigned()
    {
        var orderId = NewOrderId();
        await Given([.. Submitted(Command1, orderId), AssignOrderNumberTestData.Assigned(Command1, orderId, 610_802, TestData.At)]);
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Null(await ListedAsync(orderId));
    }

    [Fact]
    public async Task OrderAcknowledged_MovesTheOrderToAcknowledged()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Submitted(Command1, orderId),
            AssignOrderTestData.OrderAssigned1(orderId, TestData.At.AddMinutes(2)),
            AcknowledgeOrderTestData.Acknowledged1(orderId, TestData.At.AddMinutes(3))
        ]);
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal(StaffOrderStatus.Acknowledged, (await ListedAsync(orderId))?.Status);
    }

    [Fact]
    public async Task DescriptionOfWorkSubmittedAndApproved_ShowTheOrdersProgress()
    {
        var (submittedOrder, approvedOrder) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Submitted(Command1, submittedOrder),
            AssignOrderTestData.OrderAssigned1(submittedOrder, TestData.At.AddMinutes(2)),
            AcknowledgeOrderTestData.Acknowledged1(submittedOrder, TestData.At.AddMinutes(3)),
            DescriptionOfWorkTestData.Submitted1(submittedOrder, occurredAt: TestData.At.AddMinutes(4)),
            .. Submitted(Command1, approvedOrder),
            AssignOrderTestData.OrderAssigned1(approvedOrder, TestData.At.AddMinutes(2)),
            AcknowledgeOrderTestData.Acknowledged1(approvedOrder, TestData.At.AddMinutes(3)),
            DescriptionOfWorkTestData.Submitted1(approvedOrder, occurredAt: TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Approved(approvedOrder, occurredAt: TestData.At.AddMinutes(5))
        ]);
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal(StaffOrderStatus.DescriptionOfWorkAwaitingApproval, (await ListedAsync(submittedOrder))?.Status);
        Assert.Equal(StaffOrderStatus.DescriptionOfWorkApproved, (await ListedAsync(approvedOrder))?.Status);
    }

    [Fact]
    public async Task VendorAssigned_ShowsTheOrderIsAssignedToAVendorAndWhenItIsDue()
    {
        var orderId = NewOrderId();
        await Given(VendorAssignedOrder(Command1, orderId, VendorAssignmentTestData.DueDate));
        GivenSignedIn(RequestedByUsers.Director1);

        var order = await ListedAsync(orderId);

        Assert.Equal(StaffOrderStatus.VendorAssigned, order?.Status);
        Assert.Equal(VendorAssignmentTestData.DueDate, order?.DueDate);
    }

    [Fact]
    public async Task VendorsWork_MovesTheOrderThroughItsStatuses()
    {
        var (scheduledOrder, completedOrder, deliveredOrder) = (NewOrderId(), NewOrderId(), NewOrderId());
        await Given(
        [
            .. VendorAssignedOrder(Command1, scheduledOrder, VendorAssignmentTestData.DueDate),
            InspectionTestData.Scheduled1(scheduledOrder, TestData.At.AddMinutes(8)),
            .. VendorAssignedOrder(Command1, completedOrder, VendorAssignmentTestData.DueDate),
            InspectionTestData.Scheduled1(completedOrder, TestData.At.AddMinutes(8)),
            InspectionTestData.Completed1(completedOrder, TestData.At.AddMinutes(9)),
            .. VendorAssignedOrder(Command1, deliveredOrder, VendorAssignmentTestData.DueDate),
            InspectionTestData.Scheduled1(deliveredOrder, TestData.At.AddMinutes(8)),
            InspectionTestData.Completed1(deliveredOrder, TestData.At.AddMinutes(9)),
            InspectionTestData.Delivered1(deliveredOrder, occurredAt: TestData.At.AddMinutes(10))
        ]);
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Equal(StaffOrderStatus.InspectionScheduled, (await ListedAsync(scheduledOrder))?.Status);
        Assert.Equal(StaffOrderStatus.InspectionCompleted, (await ListedAsync(completedOrder))?.Status);
        var delivered = await ListedAsync(deliveredOrder);
        Assert.Equal(StaffOrderStatus.ReportDelivered, delivered?.Status);
        Assert.Equal(VendorAssignmentTestData.DueDate, delivered?.DueDate);
    }

    [Fact]
    public async Task OrderShipped_TakesTheOrderOffTheList()
    {
        var orderId = NewOrderId();
        await Given(VendorAssignedOrder(Command1, orderId, VendorAssignmentTestData.DueDate));
        await Given(
            InspectionTestData.Scheduled1(orderId, TestData.At.AddMinutes(8)),
            InspectionTestData.Completed1(orderId, TestData.At.AddMinutes(9)),
            InspectionTestData.Delivered1(orderId, occurredAt: TestData.At.AddMinutes(10)),
            ShippingTestData.Shipped1(orderId, occurredAt: TestData.At.AddMinutes(11)));
        GivenSignedIn(RequestedByUsers.Director1);

        Assert.Null(await ListedAsync(orderId));
    }

    [Fact]
    public async Task Orders_ListTheirClientsAndAssigneesNames()
    {
        var (order1, order2) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Submitted(Command2, order2),
            AssignOrderTestData.OrderAssigned(order2, RequestedByUsers.Specialist1, RequestedByUsers.Director1, TestData.At.AddMinutes(2)),
            .. Submitted(Command1, order1),
            AssignOrderNumberTestData.Assigned(Command1, order1, 610_810, TestData.At.AddMinutes(2)),
            AssignOrderTestData.OrderAssigned1(order1, TestData.At.AddMinutes(3)),
            AcknowledgeOrderTestData.Acknowledged1(order1, TestData.At.AddMinutes(4))
        ]);
        GivenSignedIn(RequestedByUsers.Specialist1);

        var page = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Equal(
        [
            new InProgressOrder(order1, 610_810, "Lakeview Credit Union", "48 Birch Hollow Rd, Asheville, NC 28803",
                Director1Id, "Tommy Jones", StaffOrderStatus.Acknowledged, DueDate: null),
            new InProgressOrder(order2, null, "Harbor National Bank", "715 Commerce Blvd, Greenville, SC 29601",
                RequestedByUsers.Specialist1.GetTenantUserId(), "Maria Lopez", StaffOrderStatus.Assigned, DueDate: null)
        ], page.Orders.Where(order => order.OrderId == order1 || order.OrderId == order2));
    }

    [Fact]
    public async Task Orders_ListTheOrdersDueFirstFirst_ThenTheOrdersWithoutADueDateByOrderNumber()
    {
        var (dueLater, dueSooner, numbered, notNumbered) = (NewOrderId(), NewOrderId(), NewOrderId(), NewOrderId());
        await Given(
        [
            .. Submitted(Command2, notNumbered),
            AssignOrderTestData.OrderAssigned1(notNumbered, TestData.At.AddMinutes(2)),
            .. Submitted(Command1, numbered),
            AssignOrderNumberTestData.Assigned(Command1, numbered, 610_820, TestData.At.AddMinutes(2)),
            AssignOrderTestData.OrderAssigned1(numbered, TestData.At.AddMinutes(3)),
            .. VendorAssignedOrder(Command1, dueLater, VendorAssignmentTestData.DueDate.AddDays(3), 610_821),
            .. VendorAssignedOrder(Command3, dueSooner, VendorAssignmentTestData.DueDate, 610_822)
        ]);
        GivenSignedIn(RequestedByUsers.Director1);

        var page = (await Grain.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Equal(
            [dueSooner, dueLater, numbered, notNumbered],
            page.Orders.Select(order => order.OrderId)
                .Where(orderId => orderId == dueLater || orderId == dueSooner || orderId == numbered || orderId == notNumbered));
    }

    [Fact]
    public async Task Orders_ArePaged()
    {
        var (order1, order2) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Submitted(Command1, order1),
            AssignOrderTestData.OrderAssigned1(order1, TestData.At.AddMinutes(2)),
            .. Submitted(Command2, order2),
            AssignOrderTestData.OrderAssigned1(order2, TestData.At.AddMinutes(2))
        ]);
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
        await Given([.. Submitted(Command1, otherTenantsOrder), AssignOrderTestData.OrderAssigned1(otherTenantsOrder, TestData.At.AddMinutes(2))]);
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
        await _projection.ProjectAsync(new CheckpointKey("kurrentdb", nameof(InProgressOrdersTests), "0"),
            events.Select(evt => new ProjectedEvent((ulong)Interlocked.Increment(ref _position), evt)).ToArray());
        await RavenDBTestServer.WaitForIndexesAsync();
    }

    /// <summary>The order as the test tenant's list shows it, or null when it isn't on the list.</summary>
    private async Task<InProgressOrder?> ListedAsync(string orderId)
        => (await Grain.GetOrdersAsync(0, int.MaxValue)).Value.Orders.SingleOrDefault(order => order.OrderId == orderId);

    private static string NewOrderId() => TenantKey.Create(TestData.TenantId, Guid.NewGuid().ToString());

    /// <summary>The events of a draft started with <paramref name="draft"/> and submitted.</summary>
    private static object[] Submitted(StartOrderDraftCommand draft, string orderId) =>
    [
        DraftStarted(draft, orderId, RequestedByUsers.ClientUser1, TestData.At),
        SubmitOrderTestData.Submitted(draft, orderId, RequestedByUsers.ClientUser1, TestData.At.AddMinutes(1))
    ];

    /// <summary>
    ///     The events of a draft started with <paramref name="draft"/>, submitted, given <paramref name="orderNumber"/> when
    ///     there is one, worked by Director1 and assigned to a vendor with the client's due date <paramref name="dueDate"/>.
    /// </summary>
    private static object[] VendorAssignedOrder(StartOrderDraftCommand draft, string orderId, DateOnly dueDate, long? orderNumber = null)
    {
        var assigned = VendorAssignmentTestData.Assigned1(orderId, orderNumber, TestData.At.AddMinutes(7));
        object[] numbered = orderNumber is { } number
            ? [AssignOrderNumberTestData.Assigned(draft, orderId, number, TestData.At.AddMinutes(2))]
            : [];
        return
        [
            .. Submitted(draft, orderId),
            .. numbered,
            AssignOrderTestData.OrderAssigned1(orderId, TestData.At.AddMinutes(3)),
            AcknowledgeOrderTestData.Acknowledged1(orderId, TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Submitted1(orderId, orderNumber, TestData.At.AddMinutes(5)),
            DescriptionOfWorkTestData.Approved(orderId, orderNumber: orderNumber, occurredAt: TestData.At.AddMinutes(6)),
            new VendorAssigned
            {
                OrderId = assigned.OrderId,
                VendorId = assigned.VendorId,
                VendorFee = assigned.VendorFee,
                VendorDueDate = assigned.VendorDueDate,
                ServiceFee = assigned.ServiceFee,
                DueDate = dueDate,
                DescriptionOfWorkId = assigned.DescriptionOfWorkId,
                DescriptionOfWorkVersion = assigned.DescriptionOfWorkVersion,
                OrderNumber = assigned.OrderNumber,
                InitiatedBy = assigned.InitiatedBy,
                OccurredAt = assigned.OccurredAt
            }
        ];
    }

    /// <summary>Signs in <paramref name="user"/> for the rest of the test; Orleans Identity reads the user from the request context.</summary>
    private static void GivenSignedIn(ClaimsPrincipal user) => RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, user);
}
