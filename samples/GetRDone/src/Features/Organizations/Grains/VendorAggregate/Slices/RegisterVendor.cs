using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain.Orleans;
using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions;
using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.SharedKernel;

using ManagedCode.Orleans.Identity.Core.Extensions;

namespace GetRDone.Organizations.Grains.VendorAggregate;

public sealed partial class VendorGrain
{
    public async Task<Result<RegisterVendorResponse>> RegisterVendorAsync(RegisterVendorCommand command)
    {
        return await Result.Success().BindTry(async () =>
        {
            TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);

            return await Result.CombineForValidation(
                    VendorId.Create(this.GetPrimaryKeyString(), tenantId).Deconstruct(out var vendorId),
                    UserId.Create(this.GetCurrentTenantUserId(tenantId), tenantId, nameof(VendorRegistered.InitiatedBy)).Deconstruct(out var initiatedBy),
                    OrganizationName.Create(command.Name, nameof(command.Name)).Deconstruct(out var name),
                    LicensedState.CreateAll(command.LicensedStates, nameof(command.LicensedStates)).Deconstruct(out var licensedStates))
                .Bind(() => OrganizationPermissions.CanManageOrganizations(this.GetCurrentUser(), initiatedBy!))
                .BindWithStreamTransaction(this, transaction =>
                {
                    if (!State.IsRegistered)
                    {
                        transaction.Apply(new VendorRegistered
                        {
                            VendorId = vendorId!,
                            Name = name!,
                            LicensedStates = licensedStates!,
                            InitiatedBy = initiatedBy!,
                            OccurredAt = DateTimeOffset.UtcNow
                        });
                    }
                })
                .Map(response => new RegisterVendorResponse(response.Changes, response.Version));
        }, _grainCallErrorHandler);
    }
}

public sealed partial class VendorState
{
    private void Handle(VendorRegistered evt)
    {
        IsRegistered = true;
        Name = evt.Name;
        LicensedStates = evt.LicensedStates;
    }
}
