using Continuum.Orleans.Tenancy;
using Continuum.Streaming;

using GetRDone.Orders.Abstractions.ReadModels;
using GetRDone.Orders.Grains.Tests.Data;
using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.FeePanel;
using GetRDone.Orders.Projections.RavenDB.UserDirectory;
using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.SharedKernel;

using ManagedCode.Orleans.Identity.Core.Constants;

namespace GetRDone.Orders.Grains.Tests.ReadModels.Lookups;

/// <summary>
///     Tests for the user directory and the fee panel: <c>Given</c> projects Organizations events into the test RavenDB
///     database with <see cref="UserDirectoryProjection"/> and <see cref="FeePanelProjection"/>, as the Subscriptions Worker
///     does, and the tests read them with <see cref="IUserDirectoryGrain"/> and <see cref="IFeePanelGrain"/>. Each test works
///     in a tenant of its own, as the database is shared.
/// </summary>
public sealed class OrganizationReadModelTests(OrdersCluster fixture) : IClassFixture<OrdersCluster>, IAsyncLifetime
{
    private static long _position;

    private readonly string _tenantId = "t" + Guid.NewGuid().ToString("N");
    private UserDirectoryProjection _userDirectory = null!;
    private FeePanelProjection _feePanel = null!;

    private string ClientId => TenantKey.Create(_tenantId, "c1");
    private string VendorId => TenantKey.Create(_tenantId, "v1");
    private string TenantUserId => TenantKey.Create(_tenantId, "0f2d9a64-3b1e-4c7a-9e85-1d6b3a0c7f12");
    private string ClientUserId => TenantKey.Create(_tenantId, "5a8c2e17-9d4b-4f6a-8c31-7e0b2d4f6a93");
    private string VendorUserId => TenantKey.Create(_tenantId, "c3e7a1b9-2f5d-4b8c-a604-9b1d3f5e7c28");

    public async ValueTask InitializeAsync()
    {
        var store = await RavenDBTestServer.GetStoreAsync();
        _userDirectory = new UserDirectoryProjection(store);
        _feePanel = new FeePanelProjection(store);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task UsersAdded_AreListedWithTheirOrganizationsName()
    {
        await Given(TenantRegistered(), ClientRegistered(), VendorRegistered("Ridge Appraisal Group", "NC"));
        await Given(TenantUserAdded(), ClientUserAdded(), VendorUserAdded());

        Assert.Equivalent(new[]
        {
            new UserDirectoryEntry(TenantUserId, "Tommy Jones", "Client Services Director", "Summit Valuation",
                "tommy.jones@summitvaluation.example", [UserRoles.ClientServicesDirector], null, null),
            new UserDirectoryEntry(ClientUserId, "John Doe", "Loan Officer", "Lakeview Credit Union",
                "john.doe@lakeviewcu.example", [UserRoles.ClientLoanOfficer], ClientId, null),
            new UserDirectoryEntry(VendorUserId, "Ryan Brooks", "Appraiser", "Ridge Appraisal Group",
                "ryan.brooks@ridgeappraisal.example", [UserRoles.Vendor], null, VendorId)
        }, await UsersAsync(), strict: true);
    }

    [Fact]
    public async Task EventsSeenAgain_LeaveTheUserDirectoryAsItIs()
    {
        await Given(ClientRegistered(), ClientUserAdded());

        // A second subscription has its own checkpoint, so it applies the same events again.
        await _userDirectory.ProjectAsync(new CheckpointKey("kurrentdb", $"{_tenantId}-again", "0"), Projected(ClientRegistered(), ClientUserAdded()),
            TestContext.Current.CancellationToken);

        var user = Assert.Single(await UsersAsync());
        Assert.Equal((ClientUserId, "Lakeview Credit Union"), (user.UserId, user.OrganizationName));
    }

    [Fact]
    public async Task UserDirectory_ListsOnlyTheTenantsUsers()
    {
        var otherTenantId = "t" + Guid.NewGuid().ToString("N");
        var otherClientId = TenantKey.Create(otherTenantId, "c1");
        await Given(
            ClientRegistered(),
            ClientUserAdded(),
            new ClientRegistered { ClientId = otherClientId, Name = "Harbor National Bank", InitiatedBy = SeedScript(), OccurredAt = TestData.At },
            ClientUserAdded(TenantKey.Create(otherTenantId, "5a8c2e17-9d4b-4f6a-8c31-7e0b2d4f6a93"), otherClientId));

        Assert.Equal([ClientUserId], (await UsersAsync()).Select(user => user.UserId));
    }

    [Fact]
    public async Task VendorRegistered_IsOnTheTenantsFeePanelWithTheStatesItIsLicensedIn()
    {
        var otherVendorId = TenantKey.Create("t" + Guid.NewGuid().ToString("N"), "v1");
        await Given(
            VendorRegistered("Ridge Appraisal Group", "NC", "SC"),
            new VendorRegistered { VendorId = otherVendorId, Name = "Cedar Point Appraisals", LicensedStates = ["NC"], InitiatedBy = SeedScript(), OccurredAt = TestData.At },
            ClientRegistered());

        Assert.Equivalent(
            new[] { new FeePanelVendor(VendorId, "Ridge Appraisal Group", ["NC", "SC"]) },
            await VendorsAsync(),
            strict: true);
    }

    /// <summary>
    ///     Projects <paramref name="events"/> as the next batch of the test's subscriptions to both read models. Each read
    ///     model has a subscription of its own, as checkpoints are kept per subscription name.
    /// </summary>
    private async Task Given(params object[] events)
    {
        var projected = Projected(events);
        await _userDirectory.ProjectAsync(new CheckpointKey("kurrentdb", $"{_tenantId}-{nameof(UserDirectoryProjection)}", "0"), projected,
            TestContext.Current.CancellationToken);
        await _feePanel.ProjectAsync(new CheckpointKey("kurrentdb", $"{_tenantId}-{nameof(FeePanelProjection)}", "0"), projected,
            TestContext.Current.CancellationToken);
    }

    private static ProjectedEvent[] Projected(params object[] events)
        => events.Select(evt => new ProjectedEvent((ulong)Interlocked.Increment(ref _position), evt)).ToArray();

    private Task<UserDirectoryEntry[]> UsersAsync()
    {
        SignIn();
        return fixture.Cluster.GrainFactory.GetUserDirectoryGrain(_tenantId).GetUsersAsync();
    }

    private Task<FeePanelVendor[]> VendorsAsync()
    {
        SignIn();
        return fixture.Cluster.GrainFactory.GetFeePanelGrain(_tenantId).GetVendorsAsync();
    }

    /// <summary>Signs in a user of the test's tenant; Orleans Identity reads the user from the request context.</summary>
    private void SignIn()
        => RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, RequestedByUsers.InTenant(RequestedByUsers.Director1, _tenantId));

    private string SeedScript() => AutomationUser.SeedScript.GetTenantUserId(_tenantId);

    private TenantRegistered TenantRegistered() => new()
    {
        TenantId = _tenantId, Name = "Summit Valuation", InitiatedBy = SeedScript(), OccurredAt = TestData.At
    };

    private ClientRegistered ClientRegistered() => new()
    {
        ClientId = ClientId, Name = "Lakeview Credit Union", InitiatedBy = SeedScript(), OccurredAt = TestData.At
    };

    private VendorRegistered VendorRegistered(string name, params string[] licensedStates) => new()
    {
        VendorId = VendorId, Name = name, LicensedStates = licensedStates, InitiatedBy = SeedScript(), OccurredAt = TestData.At
    };

    private TenantUserAdded TenantUserAdded() => new()
    {
        UserId = TenantUserId, TenantId = _tenantId, DisplayName = "Tommy Jones", Title = "Client Services Director",
        Email = "tommy.jones@summitvaluation.example", Roles = [UserRoles.ClientServicesDirector], InitiatedBy = SeedScript(),
        OccurredAt = TestData.At
    };

    private ClientUserAdded ClientUserAdded(string? userId = null, string? clientId = null) => new()
    {
        UserId = userId ?? ClientUserId, ClientId = clientId ?? ClientId, DisplayName = "John Doe", Title = "Loan Officer",
        Email = "john.doe@lakeviewcu.example", Roles = [UserRoles.ClientLoanOfficer], InitiatedBy = SeedScript(), OccurredAt = TestData.At
    };

    private VendorUserAdded VendorUserAdded() => new()
    {
        UserId = VendorUserId, VendorId = VendorId, DisplayName = "Ryan Brooks", Title = "Appraiser",
        Email = "ryan.brooks@ridgeappraisal.example", Roles = [UserRoles.Vendor], InitiatedBy = SeedScript(), OccurredAt = TestData.At
    };
}
