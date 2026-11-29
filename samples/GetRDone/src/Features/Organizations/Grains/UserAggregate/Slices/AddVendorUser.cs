using Continuum.CSharpFunctionalExtensions;
using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.UserAggregate;

public sealed partial class UserGrain
{
    public async Task<Result<AddVendorUserResponse>> AddVendorUserAsync(AddVendorUserCommand command)
    {
        return await Result.Success().BindTry(async () =>
        {
            TenantKey.Split(this.GetPrimaryKeyString(), out var tenantId, out _);
            UserId? reportsTo = null;

            var validation = Result.CombineForValidation(
                UserId.Create(this.GetPrimaryKeyString(), tenantId).Deconstruct(out var userId),
                UserId.Create(this.GetCurrentTenantUserId(tenantId), tenantId, nameof(VendorUserAdded.InitiatedBy)).Deconstruct(out var initiatedBy),
                VendorId.Create(command.VendorId, tenantId, nameof(command.VendorId)).Deconstruct(out var vendorId),
                DisplayName.Create(command.DisplayName, nameof(command.DisplayName)).Deconstruct(out var displayName),
                JobTitle.Create(command.Title, nameof(command.Title)).Deconstruct(out var title),
                EmailAddress.Create(command.Email, nameof(command.Email)).Deconstruct(out var email),
                Role.CreateAll(command.Roles, nameof(command.Roles)).Deconstruct(out var roles),
                command.ReportsToUserId is null
                    ? Result.Success()
                    : UserId.Create(command.ReportsToUserId, tenantId, nameof(command.ReportsToUserId)).Deconstruct(out reportsTo));

            return await AddUserAsync(validation, initiatedBy!, userId!, OrganizationKind.Vendor, () => vendorId!,
                    () => GrainFactory.GetGrain<IVendorGrain>(vendorId!).IsRegisteredAsync(),
                    reportsTo,
                    () => new VendorUserAdded
                    {
                        UserId = userId!,
                        VendorId = vendorId!,
                        DisplayName = displayName!,
                        Title = title!,
                        Email = email!,
                        Roles = roles!,
                        ReportsToUserId = reportsTo?.ToString(),
                        InitiatedBy = initiatedBy!,
                        OccurredAt = DateTimeOffset.UtcNow
                    })
                .Map(response => new AddVendorUserResponse(response.Changes, response.Version));
        }, _grainCallErrorHandler);
    }
}

public sealed partial class UserState
{
    private void Handle(VendorUserAdded evt)
        => Details = new UserDetails(evt.UserId, OrganizationKind.Vendor, evt.VendorId, evt.DisplayName, evt.Title, evt.Email,
            evt.Roles, evt.ReportsToUserId);
}
