using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;
using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions;
using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.SharedKernel;

using ManagedCode.Orleans.Identity.Core.Extensions;

namespace GetRDone.Organizations.Grains.ClientAggregate;

public sealed partial class ClientGrain
{
    public async Task<Result<RegisterClientResponse>> RegisterClientAsync(RegisterClientCommand command)
    {
        return await Result.Success().BindTry(async () =>
        {
            TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);

            return await Result.CombineForValidation(
                    ClientId.Create(this.GetPrimaryKeyString(), tenantId).Deconstruct(out var clientId),
                    UserId.Create(this.GetCurrentTenantUserId(tenantId), tenantId, nameof(ClientRegistered.InitiatedBy)).Deconstruct(out var initiatedBy),
                    OrganizationName.Create(command.Name, nameof(command.Name)).Deconstruct(out var name))
                .Bind(() => OrganizationPermissions.CanManageOrganizations(this.GetCurrentUser(), initiatedBy!))
                .BindWithStreamTransaction(this, transaction =>
                {
                    if (!State.IsRegistered)
                    {
                        transaction.Apply(new ClientRegistered
                        {
                            ClientId = clientId!,
                            Name = name!,
                            InitiatedBy = initiatedBy!,
                            OccurredAt = DateTimeOffset.UtcNow
                        });
                    }
                })
                .Map(response => new RegisterClientResponse(response.Changes, response.Version));
        }, _grainCallErrorHandler);
    }
}

public sealed partial class ClientState
{
    private void Handle(ClientRegistered evt)
    {
        IsRegistered = true;
        Name = evt.Name;
    }
}
