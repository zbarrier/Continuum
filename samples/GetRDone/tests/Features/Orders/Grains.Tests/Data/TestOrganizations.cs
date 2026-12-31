using Continuum.CSharpFunctionalExtensions;
using Continuum.Streaming;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.FeePanel;
using GetRDone.Orders.Projections.RavenDB.UserDirectory;
using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.SharedKernel;

using ManagedCode.Orleans.Identity.Core.Constants;

using Raven.Client.Documents;

namespace GetRDone.Orders.Grains.Tests.Data;

/// <summary>
///     The test tenant's organizations and users from <see cref="TestData"/>, as the Organizations events that register and
///     add them. <see cref="RegisterAsync"/> sends their commands to a test cluster's grains, which the order permissions and
///     notifiers ask, and <see cref="ProjectAsync"/> projects the events into the user directory and fee panel, as the
///     Subscriptions Worker does.
/// </summary>
public static class TestOrganizations
{
    private static readonly string SeedScriptUserId = AutomationUser.SeedScript.GetTenantUserId(TestData.TenantId);

    /// <summary>The events, in the order they are recorded: each organization before its users.</summary>
    public static IReadOnlyList<object> Events { get; } =
    [
        new TenantRegistered { TenantId = TestData.TenantId, Name = TestData.TenantName, InitiatedBy = SeedScriptUserId, OccurredAt = TestData.At },
        Client(TestData.LakeviewCreditUnionClientId, TestData.LakeviewCreditUnionName),
        Client(TestData.HarborNationalBankClientId, TestData.HarborNationalBankName),
        .. TestData.Vendors.Select(vendor => new VendorRegistered
        {
            VendorId = vendor.VendorId,
            Name = vendor.Name,
            LicensedStates = vendor.LicensedStates,
            InitiatedBy = SeedScriptUserId,
            OccurredAt = TestData.At
        }),
        .. TestData.Users.Select(UserAdded)
    ];

    /// <summary>Registers the organizations and adds the users in the cluster, signed in as the Seed Script.</summary>
    public static async Task RegisterAsync(IGrainFactory grainFactory)
    {
        RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, AutomationUser.SeedScript.CreatePrincipal(TestData.TenantId));
        try
        {
            foreach (var evt in Events)
            {
                var error = await (evt switch
                {
                    TenantRegistered registered => ErrorOf(grainFactory.GetTenantGrain(registered.TenantId)
                        .RegisterTenantAsync(new RegisterTenantCommand(registered.Name))),
                    ClientRegistered registered => ErrorOf(grainFactory.GetGrain<IClientGrain>(registered.ClientId)
                        .RegisterClientAsync(new RegisterClientCommand(registered.Name))),
                    VendorRegistered registered => ErrorOf(grainFactory.GetGrain<IVendorGrain>(registered.VendorId)
                        .RegisterVendorAsync(new RegisterVendorCommand(registered.Name, registered.LicensedStates))),
                    TenantUserAdded added => ErrorOf(grainFactory.GetGrain<IUserGrain>(added.UserId)
                        .AddTenantUserAsync(new AddTenantUserCommand(added.DisplayName, added.Title, added.Email, added.Roles, null))),
                    ClientUserAdded added => ErrorOf(grainFactory.GetGrain<IUserGrain>(added.UserId)
                        .AddClientUserAsync(new AddClientUserCommand(added.ClientId, added.DisplayName, added.Title, added.Email, added.Roles, null))),
                    VendorUserAdded added => ErrorOf(grainFactory.GetGrain<IUserGrain>(added.UserId)
                        .AddVendorUserAsync(new AddVendorUserCommand(added.VendorId, added.DisplayName, added.Title, added.Email, added.Roles, null))),
                    _ => throw new InvalidOperationException($"Unexpected event {evt.GetType().Name}.")
                });
                if (error is not null)
                {
                    throw new InvalidOperationException($"Seeding {evt.GetType().Name} failed: {error}");
                }
            }
        }
        finally
        {
            RequestContext.Remove(OrleansIdentityConstants.USER_CLAIMS);
        }
    }

    /// <summary>Projects the events into the user directory and the fee panel of <paramref name="store"/>.</summary>
    public static async Task ProjectAsync(IDocumentStore store)
    {
        var events = Events.Select((evt, i) => new ProjectedEvent((ulong)i + 1, evt)).ToArray();
        await new UserDirectoryProjection(store).ProjectAsync(new CheckpointKey("kurrentdb", nameof(UserDirectoryProjection), "0"), events);
        await new FeePanelProjection(store).ProjectAsync(new CheckpointKey("kurrentdb", nameof(FeePanelProjection), "0"), events);
    }

    /// <returns>The error of a failed call, or null when it succeeded.</returns>
    private static async Task<Error?> ErrorOf<T>(Task<Result<T>> call)
    {
        var result = await call;
        return result.IsFailure ? result.Error : null;
    }

    private static ClientRegistered Client(string clientId, string name)
        => new() { ClientId = clientId, Name = name, InitiatedBy = SeedScriptUserId, OccurredAt = TestData.At };

    private static UserEvent UserAdded(UserDirectoryEntry user) => user switch
    {
        { ClientId: { } clientId } => new ClientUserAdded
        {
            UserId = user.UserId, ClientId = clientId, DisplayName = user.DisplayName, Title = user.Title, Email = user.Email,
            Roles = user.Roles, InitiatedBy = SeedScriptUserId, OccurredAt = TestData.At
        },
        { VendorId: { } vendorId } => new VendorUserAdded
        {
            UserId = user.UserId, VendorId = vendorId, DisplayName = user.DisplayName, Title = user.Title, Email = user.Email,
            Roles = user.Roles, InitiatedBy = SeedScriptUserId, OccurredAt = TestData.At
        },
        _ => new TenantUserAdded
        {
            UserId = user.UserId, TenantId = TestData.TenantId, DisplayName = user.DisplayName, Title = user.Title,
            Email = user.Email, Roles = user.Roles, InitiatedBy = SeedScriptUserId, OccurredAt = TestData.At
        }
    };
}
