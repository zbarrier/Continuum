using System.Security.Claims;

using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Tenancy;
using Continuum.Streaming;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Grains.Tests.Data;
using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.ClientDashboard;

using ManagedCode.Orleans.Identity.Core.Constants;

using static GetRDone.Orders.Grains.Tests.Data.StartOrderDraftTestData;

namespace GetRDone.Orders.Grains.Tests.ReadModels.Client;

/// <summary>
///     Tests for the client dashboard's lists, the Chief Lending Officer's <see cref="IClientOrdersOverviewGrain"/> and the
///     Credit Approver's <see cref="IDescriptionsOfWorkAwaitingApprovalGrain"/> and <see cref="IApprovedDescriptionsOfWorkGrain"/>:
///     <c>Given</c> projects the events into the test RavenDB database with <see cref="ClientDashboardProjection"/>, as the
///     Subscriptions Worker does, and waits for the indexes. The database is shared, so each test checks only the orders it
///     projects.
/// </summary>
public sealed class ClientDashboardTests(OrdersCluster fixture) : IClassFixture<OrdersCluster>, IAsyncLifetime
{
    private const string PropertyAddress = "48 Birch Hollow Rd, Asheville, NC 28803";

    private static long _position;

    private ClientDashboardProjection _projection = null!;

    private IClientOrdersOverviewGrain Overview => fixture.Cluster.Client.GetClientOrdersOverviewGrain(TestData.TenantId);

    private IDescriptionsOfWorkAwaitingApprovalGrain AwaitingApproval
        => fixture.Cluster.Client.GetDescriptionsOfWorkAwaitingApprovalGrain(TestData.TenantId);

    private IApprovedDescriptionsOfWorkGrain Approved => fixture.Cluster.Client.GetApprovedDescriptionsOfWorkGrain(TestData.TenantId);

    public async ValueTask InitializeAsync() => _projection = new ClientDashboardProjection(await RavenDBTestServer.GetStoreAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task OrderSubmitted_PutsTheOrderOnTheOverviewWithWhoStartedIt()
    {
        var orderId = NewOrderId();
        await Given([.. Submitted(orderId), AssignOrderNumberTestData.Assigned(Command1, orderId, 610_970, TestData.At.AddMinutes(2))]);
        GivenSignedIn(RequestedByUsers.ChiefLendingOfficer1);

        Assert.Equal(
            new ClientOverviewOrder(orderId, 610_970, PropertyAddress, TestData.UniformResidentialAppraisal.FormTypeName,
                ClientOrderStatus.Submitted, RequestedByUsers.ClientUser1.GetTenantUserId(), "John Doe", TestData.At.AddMinutes(1)),
            await OverviewListedAsync(orderId));
    }

    [Fact]
    public async Task OrderDraftStarted_IsNotOnTheOverviewUntilItIsSubmitted()
    {
        var orderId = NewOrderId();
        await Given(DraftStarted1(orderId, TestData.At));
        GivenSignedIn(RequestedByUsers.ChiefLendingOfficer1);

        Assert.Null(await OverviewListedAsync(orderId));
    }

    [Fact]
    public async Task OrdersWork_MovesTheOrderThroughTheClientsStatuses()
    {
        var (acknowledged, awaiting, approved, completed, shipped) = (NewOrderId(), NewOrderId(), NewOrderId(), NewOrderId(), NewOrderId());
        await Given(
        [
            .. Acknowledged(acknowledged),
            .. Acknowledged(awaiting),
            DescriptionOfWorkTestData.Submitted1(awaiting, occurredAt: TestData.At.AddMinutes(4)),
            .. Acknowledged(approved),
            DescriptionOfWorkTestData.Submitted1(approved, occurredAt: TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Approved(approved, occurredAt: TestData.At.AddMinutes(5)),
            .. Inspected(completed),
            InspectionTestData.Delivered1(completed, occurredAt: TestData.At.AddMinutes(9)),
            .. Inspected(shipped),
            InspectionTestData.Delivered1(shipped, occurredAt: TestData.At.AddMinutes(9)),
            ShippingTestData.Shipped1(shipped, occurredAt: TestData.At.AddMinutes(10))
        ]);
        GivenSignedIn(RequestedByUsers.ChiefLendingOfficer1);

        Assert.Equal(ClientOrderStatus.Acknowledged, (await OverviewListedAsync(acknowledged))?.Status);
        Assert.Equal(ClientOrderStatus.DescriptionOfWorkAwaitingApproval, (await OverviewListedAsync(awaiting))?.Status);
        Assert.Equal(ClientOrderStatus.DescriptionOfWorkApproved, (await OverviewListedAsync(approved))?.Status);
        // The client doesn't see the delivered report until the AMC ships it.
        Assert.Equal(ClientOrderStatus.InspectionCompleted, (await OverviewListedAsync(completed))?.Status);
        Assert.Equal(ClientOrderStatus.Shipped, (await OverviewListedAsync(shipped))?.Status);
    }

    [Fact]
    public async Task Overview_ListsOnlyTheChiefLendingOfficersClientsOrdersMostRecentlySubmittedFirst()
    {
        var (earlierOrder, laterOrder, otherClientsOrder) = (NewOrderId(), NewOrderId(), NewOrderId());
        await Given(
        [
            DraftStarted1(earlierOrder, TestData.At),
            SubmitOrderTestData.Submitted1(earlierOrder, TestData.At.AddMinutes(1)),
            DraftStarted3(laterOrder, TestData.At),
            SubmitOrderTestData.Submitted3(laterOrder, TestData.At.AddMinutes(2)),
            DraftStarted2(otherClientsOrder, TestData.At),
            SubmitOrderTestData.Submitted2(otherClientsOrder, TestData.At.AddMinutes(3))
        ]);
        GivenSignedIn(RequestedByUsers.ChiefLendingOfficer1);

        var page = (await Overview.GetOrdersAsync(0, int.MaxValue)).Value;

        Assert.Equal(
            [laterOrder, earlierOrder],
            page.Orders.Select(order => order.OrderId)
                .Where(orderId => orderId == earlierOrder || orderId == laterOrder || orderId == otherClientsOrder));
    }

    [Fact]
    public async Task Overview_IsPaged()
    {
        var (order1, order2) = (NewOrderId(), NewOrderId());
        await Given([.. Submitted(order1), .. Submitted(order2)]);
        GivenSignedIn(RequestedByUsers.ChiefLendingOfficer1);
        var all = (await Overview.GetOrdersAsync(0, int.MaxValue)).Value;

        var page = (await Overview.GetOrdersAsync(1, 1)).Value;

        Assert.Equal(all.Orders[1], Assert.Single(page.Orders));
        Assert.Equal(all.TotalCount, page.TotalCount);
        Assert.Equal(all.Orders.Length, page.TotalCount);
    }

    [Fact]
    public async Task Overview_DoesNotListOrdersOfOtherTenants()
    {
        var otherTenantsOrder = TenantKey.Create(TestData.OtherTenantId, Guid.NewGuid().ToString());
        await Given(Submitted(otherTenantsOrder));
        GivenSignedIn(RequestedByUsers.ChiefLendingOfficer1);

        Assert.Null(await OverviewListedAsync(otherTenantsOrder));
    }

    [Theory]
    [InlineData(nameof(RequestedByUsers.ClientUser1))]
    [InlineData(nameof(RequestedByUsers.CreditApprover1))]
    [InlineData(nameof(RequestedByUsers.Director1))]
    [InlineData(nameof(RequestedByUsers.VendorUser1))]
    public async Task Overview_CanOnlyBeReadByAChiefLendingOfficer(string userName)
    {
        GivenSignedIn(User(userName));

        var result = await Overview.GetOrdersAsync(0, 10);

        Assert.Equal(ErrorCodes.PermissionDenied, Assert.IsType<RequestError>(result.Error).Code);
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 0)]
    public async Task Overview_RejectsAnInvalidPage(int skip, int take)
    {
        GivenSignedIn(RequestedByUsers.ChiefLendingOfficer1);

        var result = await Overview.GetOrdersAsync(skip, take);

        Assert.Equal(ErrorCodes.InvalidArgument, Assert.IsType<RequestError>(result.Error).Code);
    }

    [Fact]
    public async Task DescriptionOfWorkSubmitted_PutsTheOrderOnTheAwaitingApprovalList()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Acknowledged(orderId),
            AssignOrderNumberTestData.Assigned(Command1, orderId, 610_971, TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Submitted1(orderId, 610_971, TestData.At.AddMinutes(5))
        ]);
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        Assert.Equal(
            new DescriptionOfWorkAwaitingApproval(orderId, 610_971, PropertyAddress, TestData.UniformResidentialAppraisal.FormTypeName,
                DescriptionOfWorkTestData.DescriptionOfWorkId, 1, TestData.At.AddMinutes(5)),
            await AwaitingListedAsync(orderId));
    }

    [Fact]
    public async Task DescriptionOfWorkSubmitted_Again_ReplacesTheVersionAwaitingApproval()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Acknowledged(orderId),
            DescriptionOfWorkTestData.Submitted1(orderId, occurredAt: TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Submitted(DescriptionOfWorkTestData.Command2, orderId, occurredAt: TestData.At.AddMinutes(5))
        ]);
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        var listed = await AwaitingListedAsync(orderId);

        Assert.Equal(2, listed?.DescriptionOfWorkVersion);
        Assert.Equal(TestData.At.AddMinutes(5), listed?.SubmittedAt);
    }

    [Fact]
    public async Task DescriptionOfWorkApproved_TakesTheOrderOffTheAwaitingApprovalList()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Acknowledged(orderId),
            DescriptionOfWorkTestData.Submitted1(orderId, occurredAt: TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Approved(orderId, occurredAt: TestData.At.AddMinutes(5))
        ]);
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        Assert.Null(await AwaitingListedAsync(orderId));
    }

    [Fact]
    public async Task AwaitingApproval_ListsOnlyTheCreditApproversClientsDescriptionsOfWorkWaitingLongestFirst()
    {
        var (waitingLonger, waitingShorter, otherClientsOrder) = (NewOrderId(), NewOrderId(), NewOrderId());
        await Given(
        [
            .. Acknowledged(waitingShorter),
            DescriptionOfWorkTestData.Submitted1(waitingShorter, occurredAt: TestData.At.AddMinutes(6)),
            .. Acknowledged(waitingLonger),
            DescriptionOfWorkTestData.Submitted1(waitingLonger, occurredAt: TestData.At.AddMinutes(4)),
            DraftStarted2(otherClientsOrder, TestData.At),
            SubmitOrderTestData.Submitted2(otherClientsOrder, TestData.At.AddMinutes(1)),
            DescriptionOfWorkTestData.Submitted1(otherClientsOrder, occurredAt: TestData.At.AddMinutes(2))
        ]);
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        var page = (await AwaitingApproval.GetDescriptionsOfWorkAsync(0, int.MaxValue)).Value;

        Assert.Equal(
            [waitingLonger, waitingShorter],
            page.DescriptionsOfWork.Select(awaiting => awaiting.OrderId)
                .Where(orderId => orderId == waitingLonger || orderId == waitingShorter || orderId == otherClientsOrder));
    }

    [Fact]
    public async Task AwaitingApproval_ShowsAnotherClientsCreditApproverOnlyItsDescriptionsOfWork()
    {
        var (lakeviewOrder, harborOrder) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Acknowledged(lakeviewOrder),
            DescriptionOfWorkTestData.Submitted1(lakeviewOrder, occurredAt: TestData.At.AddMinutes(4)),
            DraftStarted2(harborOrder, TestData.At),
            SubmitOrderTestData.Submitted2(harborOrder, TestData.At.AddMinutes(1)),
            DescriptionOfWorkTestData.Submitted1(harborOrder, occurredAt: TestData.At.AddMinutes(2))
        ]);
        GivenSignedIn(RequestedByUsers.OtherCreditApprover1);

        var page = (await AwaitingApproval.GetDescriptionsOfWorkAsync(0, int.MaxValue)).Value;

        Assert.Contains(page.DescriptionsOfWork, awaiting => awaiting.OrderId == harborOrder);
        Assert.DoesNotContain(page.DescriptionsOfWork, awaiting => awaiting.OrderId == lakeviewOrder);
    }

    [Fact]
    public async Task AwaitingApproval_IsPaged()
    {
        var (order1, order2) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Acknowledged(order1),
            DescriptionOfWorkTestData.Submitted1(order1, occurredAt: TestData.At.AddMinutes(4)),
            .. Acknowledged(order2),
            DescriptionOfWorkTestData.Submitted1(order2, occurredAt: TestData.At.AddMinutes(4))
        ]);
        GivenSignedIn(RequestedByUsers.CreditApprover1);
        var all = (await AwaitingApproval.GetDescriptionsOfWorkAsync(0, int.MaxValue)).Value;

        var page = (await AwaitingApproval.GetDescriptionsOfWorkAsync(1, 1)).Value;

        Assert.Equal(all.DescriptionsOfWork[1], Assert.Single(page.DescriptionsOfWork));
        Assert.Equal(all.TotalCount, page.TotalCount);
        Assert.Equal(all.DescriptionsOfWork.Length, page.TotalCount);
    }

    [Theory]
    [InlineData(nameof(RequestedByUsers.ClientUser1))]
    [InlineData(nameof(RequestedByUsers.ChiefLendingOfficer1))]
    [InlineData(nameof(RequestedByUsers.Director1))]
    [InlineData(nameof(RequestedByUsers.VendorUser1))]
    public async Task AwaitingApproval_CanOnlyBeReadByACreditApprover(string userName)
    {
        GivenSignedIn(User(userName));

        var result = await AwaitingApproval.GetDescriptionsOfWorkAsync(0, 10);

        Assert.Equal(ErrorCodes.PermissionDenied, Assert.IsType<RequestError>(result.Error).Code);
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 0)]
    public async Task AwaitingApproval_RejectsAnInvalidPage(int skip, int take)
    {
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        var result = await AwaitingApproval.GetDescriptionsOfWorkAsync(skip, take);

        Assert.Equal(ErrorCodes.InvalidArgument, Assert.IsType<RequestError>(result.Error).Code);
    }

    [Fact]
    public async Task DescriptionOfWorkApproved_PutsTheOrderOnTheApproversApprovedList()
    {
        var orderId = NewOrderId();
        await Given(
        [
            .. Acknowledged(orderId),
            AssignOrderNumberTestData.Assigned(Command1, orderId, 610_972, TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Submitted1(orderId, 610_972, TestData.At.AddMinutes(5)),
            DescriptionOfWorkTestData.Submitted(DescriptionOfWorkTestData.Command2, orderId, 610_972, TestData.At.AddMinutes(6)),
            DescriptionOfWorkTestData.Approved(orderId, 2, 610_972, TestData.At.AddMinutes(7))
        ]);
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        Assert.Equal(
            new ApprovedDescriptionOfWork(orderId, 610_972, PropertyAddress, TestData.UniformResidentialAppraisal.FormTypeName,
                2, TestData.At.AddMinutes(7), ClientOrderStatus.DescriptionOfWorkApproved),
            await ApprovedListedAsync(orderId));
    }

    [Fact]
    public async Task DescriptionOfWorkSubmitted_IsNotOnTheApprovedListUntilItIsApproved()
    {
        var orderId = NewOrderId();
        await Given([.. Acknowledged(orderId), DescriptionOfWorkTestData.Submitted1(orderId, occurredAt: TestData.At.AddMinutes(4))]);
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        Assert.Null(await ApprovedListedAsync(orderId));
    }

    [Fact]
    public async Task Approved_ShowsTheOrdersStatusNow()
    {
        var orderId = NewOrderId();
        await Given(Inspected(orderId));
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        Assert.Equal(ClientOrderStatus.InspectionCompleted, (await ApprovedListedAsync(orderId))?.Status);
    }

    [Fact]
    public async Task Approved_ListsOnlyTheCreditApproversOwnApprovalsMostRecentFirst()
    {
        var (approvedEarlier, approvedLater, approvedByAnother) = (NewOrderId(), NewOrderId(), NewOrderId());
        var anotherCreditApprover = TenantKey.Create(TestData.TenantId, Guid.NewGuid().ToString());
        await Given(
        [
            .. Acknowledged(approvedEarlier),
            DescriptionOfWorkTestData.Submitted1(approvedEarlier, occurredAt: TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Approved(approvedEarlier, occurredAt: TestData.At.AddMinutes(5)),
            .. Acknowledged(approvedLater),
            DescriptionOfWorkTestData.Submitted1(approvedLater, occurredAt: TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Approved(approvedLater, occurredAt: TestData.At.AddMinutes(6)),
            .. Acknowledged(approvedByAnother),
            DescriptionOfWorkTestData.Submitted1(approvedByAnother, occurredAt: TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Approved(approvedByAnother, occurredAt: TestData.At.AddMinutes(7),
                approverUserId: anotherCreditApprover)
        ]);
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        var page = (await Approved.GetDescriptionsOfWorkAsync(0, int.MaxValue)).Value;

        Assert.Equal(
            [approvedLater, approvedEarlier],
            page.DescriptionsOfWork.Select(approved => approved.OrderId)
                .Where(orderId => orderId == approvedEarlier || orderId == approvedLater || orderId == approvedByAnother));
    }

    [Fact]
    public async Task Approved_IsPaged()
    {
        var (order1, order2) = (NewOrderId(), NewOrderId());
        await Given(
        [
            .. Acknowledged(order1),
            DescriptionOfWorkTestData.Submitted1(order1, occurredAt: TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Approved(order1, occurredAt: TestData.At.AddMinutes(5)),
            .. Acknowledged(order2),
            DescriptionOfWorkTestData.Submitted1(order2, occurredAt: TestData.At.AddMinutes(4)),
            DescriptionOfWorkTestData.Approved(order2, occurredAt: TestData.At.AddMinutes(5))
        ]);
        GivenSignedIn(RequestedByUsers.CreditApprover1);
        var all = (await Approved.GetDescriptionsOfWorkAsync(0, int.MaxValue)).Value;

        var page = (await Approved.GetDescriptionsOfWorkAsync(1, 1)).Value;

        Assert.Equal(all.DescriptionsOfWork[1], Assert.Single(page.DescriptionsOfWork));
        Assert.Equal(all.TotalCount, page.TotalCount);
        Assert.Equal(all.DescriptionsOfWork.Length, page.TotalCount);
    }

    [Theory]
    [InlineData(nameof(RequestedByUsers.ClientUser1))]
    [InlineData(nameof(RequestedByUsers.ChiefLendingOfficer1))]
    [InlineData(nameof(RequestedByUsers.Director1))]
    [InlineData(nameof(RequestedByUsers.VendorUser1))]
    public async Task Approved_CanOnlyBeReadByACreditApprover(string userName)
    {
        GivenSignedIn(User(userName));

        var result = await Approved.GetDescriptionsOfWorkAsync(0, 10);

        Assert.Equal(ErrorCodes.PermissionDenied, Assert.IsType<RequestError>(result.Error).Code);
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 0)]
    public async Task Approved_RejectsAnInvalidPage(int skip, int take)
    {
        GivenSignedIn(RequestedByUsers.CreditApprover1);

        var result = await Approved.GetDescriptionsOfWorkAsync(skip, take);

        Assert.Equal(ErrorCodes.InvalidArgument, Assert.IsType<RequestError>(result.Error).Code);
    }

    /// <summary>Projects <paramref name="events"/> as the next batch of the test subscription and waits for the indexes.</summary>
    private async Task Given(params object[] events)
    {
        await _projection.ProjectAsync(new CheckpointKey("kurrentdb", nameof(ClientDashboardTests), "0"),
            events.Select(evt => new ProjectedEvent((ulong)Interlocked.Increment(ref _position), evt)).ToArray());
        await RavenDBTestServer.WaitForIndexesAsync();
    }

    /// <summary>The order as the signed-in Chief Lending Officer's overview shows it, or null when it isn't on it.</summary>
    private async Task<ClientOverviewOrder?> OverviewListedAsync(string orderId)
        => (await Overview.GetOrdersAsync(0, int.MaxValue)).Value.Orders.SingleOrDefault(order => order.OrderId == orderId);

    /// <summary>The order as the signed-in Credit Approver's list shows it, or null when it isn't on it.</summary>
    private async Task<DescriptionOfWorkAwaitingApproval?> AwaitingListedAsync(string orderId)
        => (await AwaitingApproval.GetDescriptionsOfWorkAsync(0, int.MaxValue)).Value.DescriptionsOfWork
            .SingleOrDefault(awaiting => awaiting.OrderId == orderId);

    /// <summary>The order as the signed-in Credit Approver's approved list shows it, or null when it isn't on it.</summary>
    private async Task<ApprovedDescriptionOfWork?> ApprovedListedAsync(string orderId)
        => (await Approved.GetDescriptionsOfWorkAsync(0, int.MaxValue)).Value.DescriptionsOfWork
            .SingleOrDefault(approved => approved.OrderId == orderId);

    private static string NewOrderId() => TenantKey.Create(TestData.TenantId, Guid.NewGuid().ToString());

    /// <summary>The events of a draft started with <c>Command1</c> and submitted.</summary>
    private static object[] Submitted(string orderId) =>
    [
        DraftStarted1(orderId, TestData.At),
        SubmitOrderTestData.Submitted1(orderId, TestData.At.AddMinutes(1))
    ];

    /// <summary>The events of <see cref="Submitted"/>, then assigned to Director1, who acknowledged it.</summary>
    private static object[] Acknowledged(string orderId) =>
    [
        .. Submitted(orderId),
        AssignOrderTestData.OrderAssigned1(orderId, TestData.At.AddMinutes(2)),
        AcknowledgeOrderTestData.Acknowledged1(orderId, TestData.At.AddMinutes(3))
    ];

    /// <summary>The events of <see cref="Acknowledged"/>, then through the approved description of work to the completed inspection.</summary>
    private static object[] Inspected(string orderId) =>
    [
        .. Acknowledged(orderId),
        DescriptionOfWorkTestData.Submitted1(orderId, occurredAt: TestData.At.AddMinutes(4)),
        DescriptionOfWorkTestData.Approved(orderId, occurredAt: TestData.At.AddMinutes(5)),
        VendorAssignmentTestData.Assigned1(orderId, occurredAt: TestData.At.AddMinutes(6)),
        InspectionTestData.Scheduled1(orderId, TestData.At.AddMinutes(7)),
        InspectionTestData.Completed1(orderId, TestData.At.AddMinutes(8))
    ];

    private static ClaimsPrincipal User(string name) => name switch
    {
        nameof(RequestedByUsers.ClientUser1) => RequestedByUsers.ClientUser1,
        nameof(RequestedByUsers.CreditApprover1) => RequestedByUsers.CreditApprover1,
        nameof(RequestedByUsers.ChiefLendingOfficer1) => RequestedByUsers.ChiefLendingOfficer1,
        nameof(RequestedByUsers.Director1) => RequestedByUsers.Director1,
        nameof(RequestedByUsers.VendorUser1) => RequestedByUsers.VendorUser1,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null)
    };

    /// <summary>Signs in <paramref name="user"/> for the rest of the test; Orleans Identity reads the user from the request context.</summary>
    private static void GivenSignedIn(ClaimsPrincipal user) => RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, user);
}
