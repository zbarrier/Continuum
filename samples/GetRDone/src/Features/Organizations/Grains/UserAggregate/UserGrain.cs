using Continuum.CSharpFunctionalExtensions;
using Continuum.CSharpFunctionalExtensions.Orleans;
using Continuum.Domain;
using Continuum.Domain.Orleans;

using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.SharedKernel;

using ManagedCode.Orleans.Identity.Core.Extensions;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;

using Orleans.Providers;

namespace GetRDone.Organizations.Grains.UserAggregate;

[Authorize]
[GrainType("user")]
[LogConsistencyProvider(ProviderName = "EventLog")]
public sealed partial class UserGrain : EventDrivenGrain<UserState, UserEvent>, IUserGrain
{
    private readonly Func<Exception, Error> _grainCallErrorHandler;

    public UserGrain(IServiceProvider serviceProvider, ILogger<UserGrain> logger)
        : base(serviceProvider, "kurrentdb")
    {
        _grainCallErrorHandler = ex => GlobalGrainErrorHandler.Default(ex, logger);
    }

    public Task<Result<UserDetails>> GetUserAsync()
        => Task.FromResult(State.Details is { } details
            ? Result.Success(details)
            : Result.Failure<UserDetails>(RequestErrors.NewNotFound("The user was not found.")));

    /// <summary>
    ///     Adds the user to the organization, after checking the caller may add users. A user already added to the
    ///     organization is left as they are, without checking anything else, so the command can safely be retried; a user
    ///     of another organization is rejected. Otherwise the organization must be registered, and the user they report
    ///     to, if any, must belong to it.
    /// </summary>
    private Task<Result<IStreamTransactionResponse>> AddUserAsync(
        Result validation,
        UserId initiatedBy,
        UserId userId,
        OrganizationKind organizationKind,
        Func<string> organizationId,
        Func<Task<Result>> isOrganizationRegistered,
        UserId? reportsTo,
        Func<UserEvent> userAdded)
    {
        return validation
            .Bind(() => OrganizationPermissions.CanManageOrganizations(this.GetCurrentUser(), initiatedBy))
            .Ensure(() => State.Details is null
                    || (State.Details.OrganizationKind == organizationKind && State.Details.OrganizationId == organizationId()),
                () => RequestErrors.NewAlreadyExists("The user already belongs to another organization."))
            .Bind(() => State.Details is not null
                ? Task.FromResult(Result.Success())
                : CanBeAddedAsync(userId, organizationKind, organizationId(), isOrganizationRegistered, reportsTo))
            .BindWithStreamTransaction(this, transaction =>
            {
                if (State.Details is null)
                {
                    transaction.Apply(userAdded());
                }
            });
    }

    private async Task<Result> CanBeAddedAsync(
        UserId userId,
        OrganizationKind organizationKind,
        string organizationId,
        Func<Task<Result>> isOrganizationRegistered,
        UserId? reportsTo)
    {
        var registered = await isOrganizationRegistered();
        if (registered.IsFailure)
        {
            return registered.Error.Code == ErrorCodes.NotFound
                ? Result.Failure(RequestErrors.NewInvalidArg(organizationKind switch
                {
                    OrganizationKind.Tenant => "The tenant is not registered.",
                    OrganizationKind.Client => "The client is not registered.",
                    _ => "The vendor is not registered."
                }))
                : registered;
        }

        if (reportsTo is null)
        {
            return Result.Success();
        }
        if (reportsTo == userId)
        {
            return Result.Failure(RequestErrors.NewInvalidArg("A user can't report to themselves."));
        }

        var manager = await GrainFactory.GetGrain<IUserGrain>(reportsTo).GetUserAsync();
        if (manager.IsFailure)
        {
            return manager.Error.Code == ErrorCodes.NotFound
                ? Result.Failure(RequestErrors.NewInvalidArg("The user they report to was not found."))
                : Result.Failure(manager.Error);
        }

        return manager.Value.OrganizationKind == organizationKind && manager.Value.OrganizationId == organizationId
            ? Result.Success()
            : Result.Failure(RequestErrors.NewInvalidArg("A user can only report to a user of the same organization."));
    }
}

[GenerateSerializer]
public sealed partial class UserState : EventDrivenState<UserState, UserEvent>
{
    public UserState()
    {
        On<TenantUserAdded>(Handle);
        On<ClientUserAdded>(Handle);
        On<VendorUserAdded>(Handle);
    }

    /// <summary>Who the user is and where they belong, or <see langword="null"/> before they are added.</summary>
    [Id(0)] public UserDetails? Details { get; private set; }
}
