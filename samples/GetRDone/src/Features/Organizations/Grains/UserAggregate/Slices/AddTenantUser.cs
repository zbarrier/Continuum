using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions;
using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.UserAggregate;

public sealed partial class UserGrain
{
    public async Task<Result<AddTenantUserResponse>> AddTenantUserAsync(AddTenantUserCommand command)
    {
        return await Result.Success().BindTry(async () =>
        {
            TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);
            UserId? reportsTo = null;

            var validation = Result.CombineForValidation(
                UserId.Create(this.GetPrimaryKeyString(), tenantId).Deconstruct(out var userId),
                UserId.Create(this.GetCurrentTenantUserId(tenantId), tenantId, nameof(TenantUserAdded.InitiatedBy)).Deconstruct(out var initiatedBy),
                DisplayName.Create(command.DisplayName, nameof(command.DisplayName)).Deconstruct(out var displayName),
                JobTitle.Create(command.Title, nameof(command.Title)).Deconstruct(out var title),
                EmailAddress.Create(command.Email, nameof(command.Email)).Deconstruct(out var email),
                Role.CreateAll(command.Roles, nameof(command.Roles)).Deconstruct(out var roles),
                command.ReportsToUserId is null
                    ? Result.Success()
                    : UserId.Create(command.ReportsToUserId, tenantId, nameof(command.ReportsToUserId)).Deconstruct(out reportsTo));

            return await AddUserAsync(validation, initiatedBy!, userId!, OrganizationKind.Tenant, () => tenantId!,
                    () => GrainFactory.GetTenantGrain(tenantId).IsRegisteredAsync(),
                    reportsTo,
                    () => new TenantUserAdded
                    {
                        UserId = userId!,
                        TenantId = tenantId!,
                        DisplayName = displayName!,
                        Title = title!,
                        Email = email!,
                        Roles = roles!,
                        ReportsToUserId = reportsTo?.ToString(),
                        InitiatedBy = initiatedBy!,
                        OccurredAt = DateTimeOffset.UtcNow
                    })
                .Map(response => new AddTenantUserResponse(response.Changes, response.Version));
        }, _grainCallErrorHandler);
    }
}

public sealed partial class UserState
{
    private void Handle(TenantUserAdded evt)
        => Details = new UserDetails(evt.UserId, OrganizationKind.Tenant, evt.TenantId, evt.DisplayName, evt.Title, evt.Email,
            evt.Roles, evt.ReportsToUserId);
}
