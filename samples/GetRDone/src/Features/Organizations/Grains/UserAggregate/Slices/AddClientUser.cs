using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions;
using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.UserAggregate;

public sealed partial class UserGrain
{
    public async Task<Result<AddClientUserResponse>> AddClientUserAsync(AddClientUserCommand command)
    {
        return await Result.Success().BindTry(async () =>
        {
            TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);
            UserId? reportsTo = null;

            var validation = Result.CombineForValidation(
                UserId.Create(this.GetPrimaryKeyString(), tenantId).Deconstruct(out var userId),
                UserId.Create(this.GetCurrentTenantUserId(tenantId), tenantId, nameof(ClientUserAdded.InitiatedBy)).Deconstruct(out var initiatedBy),
                ClientId.Create(command.ClientId, tenantId, nameof(command.ClientId)).Deconstruct(out var clientId),
                DisplayName.Create(command.DisplayName, nameof(command.DisplayName)).Deconstruct(out var displayName),
                JobTitle.Create(command.Title, nameof(command.Title)).Deconstruct(out var title),
                EmailAddress.Create(command.Email, nameof(command.Email)).Deconstruct(out var email),
                Role.CreateAll(command.Roles, nameof(command.Roles)).Deconstruct(out var roles),
                command.ReportsToUserId is null
                    ? Result.Success()
                    : UserId.Create(command.ReportsToUserId, tenantId, nameof(command.ReportsToUserId)).Deconstruct(out reportsTo));

            return await AddUserAsync(validation, initiatedBy!, userId!, OrganizationKind.Client, () => clientId!,
                    () => GrainFactory.GetGrain<IClientGrain>(clientId!).IsRegisteredAsync(),
                    reportsTo,
                    () => new ClientUserAdded
                    {
                        UserId = userId!,
                        ClientId = clientId!,
                        DisplayName = displayName!,
                        Title = title!,
                        Email = email!,
                        Roles = roles!,
                        ReportsToUserId = reportsTo?.ToString(),
                        InitiatedBy = initiatedBy!,
                        OccurredAt = DateTimeOffset.UtcNow
                    })
                .Map(response => new AddClientUserResponse(response.Changes, response.Version));
        }, _grainCallErrorHandler);
    }
}

public sealed partial class UserState
{
    private void Handle(ClientUserAdded evt)
        => Details = new UserDetails(evt.UserId, OrganizationKind.Client, evt.ClientId, evt.DisplayName, evt.Title, evt.Email,
            evt.Roles, evt.ReportsToUserId);
}
