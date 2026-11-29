using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;
using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions;
using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.SharedKernel;

using ManagedCode.Orleans.Identity.Core.Extensions;

namespace GetRDone.Organizations.Grains.TenantAggregate;

public sealed partial class TenantGrain
{
    public async Task<Result<RegisterTenantResponse>> RegisterTenantAsync(RegisterTenantCommand command)
    {
        return await Result.Success().BindTry(async () =>
        {
            TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out var key);

            return await Result.CombineForValidation(
                    UserId.Create(this.GetCurrentTenantUserId(tenantId), tenantId, nameof(TenantRegistered.InitiatedBy)).Deconstruct(out var initiatedBy),
                    OrganizationName.Create(command.Name, nameof(command.Name)).Deconstruct(out var name))
                .Ensure(() => key == TenantGrainFactoryExtensions.DefaultKey,
                    () => RequestErrors.NewInvalidArg("A tenant grain is keyed '{{TenantId}}|default'."))
                .Bind(() => OrganizationPermissions.CanManageOrganizations(this.GetCurrentUser(), initiatedBy!))
                .BindWithStreamTransaction(this, transaction =>
                {
                    if (!State.IsRegistered)
                    {
                        transaction.Apply(new TenantRegistered
                        {
                            TenantId = tenantId!,
                            Name = name!,
                            InitiatedBy = initiatedBy!,
                            OccurredAt = DateTimeOffset.UtcNow
                        });
                    }
                })
                .Map(response => new RegisterTenantResponse(response.Changes, response.Version));
        }, _grainCallErrorHandler);
    }
}

public sealed partial class TenantState
{
    private void Handle(TenantRegistered evt)
    {
        IsRegistered = true;
        Name = evt.Name;
    }
}
