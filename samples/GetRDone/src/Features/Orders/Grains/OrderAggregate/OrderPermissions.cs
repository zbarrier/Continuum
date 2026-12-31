using System.Net;
using System.Security.Claims;

using Continuum.CSharpFunctionalExtensions;

using GetRDone.Orders.Abstractions;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Orders.Grains.OrderAggregate;

/// <summary>Decides who may start and change orders.</summary>
/// <remarks>
///     The sample keeps the rules simple: a Loan Officer of a client may start an order for their own client, only the user
///     who started an order may change it, and a Credit Approver of the order's client approves its description of work. A
///     full application would check the user's permissions within the tenant. Who a user is and whether a vendor is
///     registered come from their grains in the Organizations feature, which are always current.
/// </remarks>
public interface IOrderPermissions
{
    /// <summary>Only a Loan Officer of the client starts orders for it.</summary>
    Task<Result> CanStartOrderAsync(UserId userId, ClientId clientId);

    Result CanChangeOrder(UserId userId, OrderState order);

    Result CanViewOrder(UserId userId, OrderState order);

    /// <summary>Only the Order Number Assigner automation issues order numbers.</summary>
    Result CanIssueOrderNumbers(UserId userId);

    /// <summary>Only the Order Number Assigner automation gives orders their numbers.</summary>
    Result CanAssignOrderNumber(UserId userId);

    /// <summary>Only the New Order Notifier automation sends the new order notice and asks whether it was sent.</summary>
    Result CanSendNewOrderNotice(UserId userId);

    /// <summary>Only the Client Services Director or Manager or the tenant admin assigns orders.</summary>
    Result CanAssignOrder(ClaimsPrincipal user);

    /// <summary>
    ///     Orders are assigned only to the AMC's staff (the tenant's users, other than its automation accounts), and only to
    ///     the assigner or staff ranked below them; the Tenant Admin assigns to any staff (<see cref="StaffRoles.MayAssignTo"/>).
    ///     The assigner's roles come from their claims, as for <see cref="CanAssignOrder"/>, and the assignee's from their
    ///     grain.
    /// </summary>
    Task<Result> CanBeAssignedOrderAsync(ClaimsPrincipal assigner, UserId assignerId, UserId assigneeId);

    /// <summary>Only the staff member the order is assigned to acknowledges it.</summary>
    Result CanAcknowledgeOrder(UserId userId, OrderState order);

    /// <summary>
    ///     The staff member the order is assigned to, the Client Services Director or Manager or the tenant admin requests documents
    ///     from the client.
    /// </summary>
    Result CanRequestClientDocument(ClaimsPrincipal user, UserId userId, OrderState order);

    /// <summary>Only the Document Request Notifier automation sends document request notices and asks whether they were sent.</summary>
    Result CanSendDocumentRequestNotice(UserId userId);

    /// <summary>Only the client user the document was requested from provides it.</summary>
    Result CanProvideRequestedDocument(UserId userId, OrderDocumentRequest request);

    /// <summary>
    ///     The staff member the order is assigned to, the Client Services Director or Manager or the tenant admin submits the description
    ///     of work.
    /// </summary>
    Result CanSubmitDescriptionOfWork(ClaimsPrincipal user, UserId userId, OrderState order);

    /// <summary>
    ///     Only a Credit Approver of the order's client approves its description of work; neither a Loan Officer nor the Chief
    ///     Lending Officer may.
    /// </summary>
    Task<Result> CanApproveDescriptionOfWorkAsync(UserId userId, OrderState order);

    /// <summary>The notice of a description of work to approve goes only to Credit Approvers of the order's client.</summary>
    Task<Result> AreCreditApproversAsync(OrderState order, IReadOnlyCollection<string> userIds);

    /// <summary>
    ///     Only the Description of Work Approval Notifier automation sends the notices of descriptions of work to approve and
    ///     asks whether one is due.
    /// </summary>
    Result CanSendDescriptionOfWorkSubmittedNotice(UserId userId);

    /// <summary>
    ///     Only the Description of Work Approved Notifier automation sends the notice of an approved description of work and
    ///     asks whether it was sent.
    /// </summary>
    Result CanSendDescriptionOfWorkApprovedNotice(UserId userId);

    /// <summary>
    ///     The staff member the order is assigned to, the Client Services Director or Manager or the tenant admin assigns the order to a
    ///     vendor.
    /// </summary>
    Result CanAssignVendor(ClaimsPrincipal user, UserId userId, OrderState order);

    /// <summary>Orders are assigned only to the tenant's registered vendors.</summary>
    Task<Result> CanBeAssignedVendorAsync(VendorId vendorId);

    /// <summary>The notice of an assigned order goes only to users of the vendor the order is assigned to.</summary>
    Task<Result> AreVendorUsersAsync(VendorId vendorId, IReadOnlyCollection<string> userIds);

    /// <summary>Only the Vendor Assignment Notifier automation sends the notice of an assigned order and asks whether it was sent.</summary>
    Result CanSendVendorAssignedNotice(UserId userId);

    /// <summary>
    ///     Only users of the vendor the order is assigned to schedule and complete its inspection and deliver its report.
    /// </summary>
    Task<Result> CanDoVendorWorkAsync(UserId userId, OrderState order);

    /// <summary>Only the Report Delivered Notifier automation sends the notice of a delivered report and asks whether it was sent.</summary>
    Result CanSendReportDeliveredNotice(UserId userId);

    /// <summary>
    ///     The staff member the order is assigned to, the Client Services Director or Manager or the tenant admin ships the order.
    /// </summary>
    Result CanShipOrder(ClaimsPrincipal user, UserId userId, OrderState order);

    /// <summary>Only the Order Shipped Notifier automation sends the notice of a shipped order and asks whether it was sent.</summary>
    Result CanSendOrderShippedNotice(UserId userId);
}

public sealed class OrderPermissions(IGrainFactory grainFactory) : IOrderPermissions
{
    public Task<Result> CanStartOrderAsync(UserId userId, ClientId clientId)
        => CheckUserAsync((string)userId,
            user => IsClientUser(user, (string)clientId, UserRoles.ClientLoanOfficer),
            () => RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only a Loan Officer of the client can start its orders."));

    public Result CanChangeOrder(UserId userId, OrderState order)
        => order.StartedBy == (string)userId
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "You can only change orders you started."));

    public Result CanViewOrder(UserId userId, OrderState order)
        => order.StartedBy == (string)userId
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "You can only view orders you started."));

    public Result CanIssueOrderNumbers(UserId userId)
        => IsOrderNumberAssigner(userId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the Order Number Assigner can issue order numbers."));

    public Result CanAssignOrderNumber(UserId userId)
        => IsOrderNumberAssigner(userId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the Order Number Assigner can assign order numbers."));

    public Result CanSendNewOrderNotice(UserId userId)
        => userId.TenantId is { } tenantId && (string)userId == AutomationUser.NewOrderNotifier.GetTenantUserId(tenantId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the New Order Notifier can send new order notices."));

    public Result CanAssignOrder(ClaimsPrincipal user)
        => user.IsInAnyRole(StaffRoles.OrderAssigners)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the Client Services Director or Manager or the tenant admin can assign orders."));

    public async Task<Result> CanBeAssignedOrderAsync(ClaimsPrincipal assigner, UserId assignerId, UserId assigneeId)
    {
        var assignee = await grainFactory.GetGrain<IUserGrain>((string)assigneeId).GetUserAsync();
        if (assignee.IsFailure && assignee.Error.Code != ErrorCodes.NotFound)
        {
            return Result.Failure(assignee.Error);
        }
        if (assignee.IsFailure
            || assignee.Value.OrganizationKind != OrganizationKind.Tenant
            || assignee.Value.Roles.Contains(UserRoles.Automation))
        {
            return Result.Failure(RequestErrors.NewInvalidArg("Orders can only be assigned to the AMC's staff."));
        }

        var assignerRoles = UserRoles.All.Where(role => assigner.IsInAnyRole([role])).ToArray();
        return StaffRoles.MayAssignTo((string)assignerId, assignerRoles, (string)assigneeId, assignee.Value.Roles)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "You can only assign orders to yourself or to staff ranked below you."));
    }

    public Result CanAcknowledgeOrder(UserId userId, OrderState order)
        => order.AssignedTo is null || order.AssignedTo == (string)userId
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the staff member the order is assigned to can acknowledge it."));

    public Result CanRequestClientDocument(ClaimsPrincipal user, UserId userId, OrderState order)
        => order.AssignedTo == (string)userId || user.IsInAnyRole(StaffRoles.OrderAssigners)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the staff member the order is assigned to, the Client Services Director or Manager or the tenant admin can request a document."));

    public Result CanSendDocumentRequestNotice(UserId userId)
        => userId.TenantId is { } tenantId && (string)userId == AutomationUser.DocumentRequestNotifier.GetTenantUserId(tenantId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the Document Request Notifier can send document request notices."));

    public Result CanProvideRequestedDocument(UserId userId, OrderDocumentRequest request)
        => request.RequestedFromUserId == (string)userId
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the client the document was requested from can provide it."));

    public Result CanSubmitDescriptionOfWork(ClaimsPrincipal user, UserId userId, OrderState order)
        => order.AssignedTo == (string)userId || user.IsInAnyRole(StaffRoles.OrderAssigners)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the staff member the order is assigned to, the Client Services Director or Manager or the tenant admin can submit the description of work."));

    public Task<Result> CanApproveDescriptionOfWorkAsync(UserId userId, OrderState order)
        => CheckUserAsync((string)userId,
            user => order.ClientId is { } clientId && IsClientUser(user, clientId, UserRoles.ClientCreditApprover),
            () => RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only a Credit Approver of the order's client can approve its description of work."));

    public async Task<Result> AreCreditApproversAsync(OrderState order, IReadOnlyCollection<string> userIds)
    {
        var checks = await Task.WhenAll(userIds.Select(userId => CheckUserAsync(userId,
            user => order.ClientId is { } clientId && IsClientUser(user, clientId, UserRoles.ClientCreditApprover),
            () => RequestErrors.NewInvalidArg("The notice must go only to Credit Approvers of the order's client."))));
        foreach (var check in checks)
        {
            if (check.IsFailure)
            {
                return check;
            }
        }
        return Result.Success();
    }

    public Result CanSendDescriptionOfWorkSubmittedNotice(UserId userId)
        => IsAutomation(AutomationUser.DescriptionOfWorkApprovalNotifier, userId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the Description of Work Approval Notifier can send the notices of descriptions of work to approve."));

    public Result CanSendDescriptionOfWorkApprovedNotice(UserId userId)
        => IsAutomation(AutomationUser.DescriptionOfWorkApprovedNotifier, userId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the Description of Work Approved Notifier can send the notices of approved descriptions of work."));

    public Result CanAssignVendor(ClaimsPrincipal user, UserId userId, OrderState order)
        => order.AssignedTo == (string)userId || user.IsInAnyRole(StaffRoles.OrderAssigners)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the staff member the order is assigned to, the Client Services Director or Manager or the tenant admin can assign the order to a vendor."));

    public async Task<Result> CanBeAssignedVendorAsync(VendorId vendorId)
    {
        var registered = await grainFactory.GetGrain<IVendorGrain>((string)vendorId).IsRegisteredAsync();
        return registered.IsFailure && registered.Error.Code == ErrorCodes.NotFound
            ? Result.Failure(RequestErrors.NewInvalidArg("Orders can only be assigned to the tenant's registered vendors."))
            : registered;
    }

    public async Task<Result> AreVendorUsersAsync(VendorId vendorId, IReadOnlyCollection<string> userIds)
    {
        var checks = await Task.WhenAll(userIds.Select(userId => CheckUserAsync(userId,
            user => IsVendorUser(user, (string)vendorId),
            () => RequestErrors.NewInvalidArg("The notice must go only to users of the vendor the order is assigned to."))));
        foreach (var check in checks)
        {
            if (check.IsFailure)
            {
                return check;
            }
        }
        return Result.Success();
    }

    public Result CanSendVendorAssignedNotice(UserId userId)
        => IsAutomation(AutomationUser.VendorAssignmentNotifier, userId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the Vendor Assignment Notifier can send the notices of orders assigned to vendors."));

    public Task<Result> CanDoVendorWorkAsync(UserId userId, OrderState order)
    {
        static Error Denied() => RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
            "Only users of the vendor the order is assigned to can work on it.");

        return order.VendorAssignment is { } assignment
            ? CheckUserAsync((string)userId, user => IsVendorUser(user, assignment.VendorId), Denied)
            : Task.FromResult(Result.Failure(Denied()));
    }

    public Result CanSendReportDeliveredNotice(UserId userId)
        => IsAutomation(AutomationUser.ReportDeliveredNotifier, userId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the Report Delivered Notifier can send the notices of delivered reports."));

    public Result CanShipOrder(ClaimsPrincipal user, UserId userId, OrderState order)
        => order.AssignedTo == (string)userId || user.IsInAnyRole(StaffRoles.OrderAssigners)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the staff member the order is assigned to, the Client Services Director or Manager or the tenant admin can ship the order."));

    public Result CanSendOrderShippedNotice(UserId userId)
        => IsAutomation(AutomationUser.OrderShippedNotifier, userId)
            ? Result.Success()
            : Result.Failure(RequestErrors.New(HttpStatusCode.Forbidden, Grpc.Core.StatusCode.PermissionDenied,
                "Only the Order Shipped Notifier can send the notices of shipped orders."));

    private static bool IsAutomation(AutomationUser account, UserId userId)
        => userId.TenantId is { } tenantId && (string)userId == account.GetTenantUserId(tenantId);

    /// <summary>
    ///     Checks who the user is with their grain: fails with <paramref name="denied"/> when they were never added or
    ///     <paramref name="isAllowed"/> is false. Any other failure is returned as it is, rather than as a permission the
    ///     user lacks.
    /// </summary>
    private async Task<Result> CheckUserAsync(string userId, Func<UserDetails, bool> isAllowed, Func<Error> denied)
    {
        var user = await grainFactory.GetGrain<IUserGrain>(userId).GetUserAsync();
        if (user.IsFailure)
        {
            return Result.Failure(user.Error.Code == ErrorCodes.NotFound ? denied() : user.Error);
        }
        return isAllowed(user.Value) ? Result.Success() : Result.Failure(denied());
    }

    private static bool IsVendorUser(UserDetails user, string vendorId)
        => user.OrganizationKind == OrganizationKind.Vendor && user.OrganizationId == vendorId;

    private static bool IsClientUser(UserDetails user, string clientId, string role)
        => user.OrganizationKind == OrganizationKind.Client && user.OrganizationId == clientId && user.Roles.Contains(role);

    private static bool IsOrderNumberAssigner(UserId userId)
        => userId.TenantId is { } tenantId && (string)userId == AutomationUser.OrderNumberAssigner.GetTenantUserId(tenantId);
}
