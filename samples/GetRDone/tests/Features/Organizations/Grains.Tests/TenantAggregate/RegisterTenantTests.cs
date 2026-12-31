using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.Domain.Orleans.TestHarness;
using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.Organizations.Grains.TenantAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.Tests.TenantAggregate;

/// <summary>Given/When/Then tests for registering a tenant. Each test uses a new tenant.</summary>
public sealed class RegisterTenantTests
    : EventDrivenGrainTestHarness<ITenantGrain, TenantGrain, TenantState, TenantEvent>, IClassFixture<OrganizationsCluster>
{
    private readonly TestData _data;

    public RegisterTenantTests(OrganizationsCluster fixture) : this(fixture, new TestData()) { }

    private RegisterTenantTests(OrganizationsCluster fixture, TestData data) : base(fixture.Cluster, data.TenantGrainId) => _data = data;

    private ITenantGrain Tenant => Cluster.GrainFactory.GetTenantGrain(_data.TenantId);

    [Fact]
    public async Task RegisterTenant_RecordsTheTenantRegistered()
    {
        var before = DateTimeOffset.UtcNow;
        _data.SignInAsSeedScript();
        await Given();

        await When(() => Tenant.RegisterTenantAsync(new RegisterTenantCommand(TestData.TenantName)));

        Then<RegisterTenantResponse>(response =>
        {
            Assert.Equal(1, response.Version);
            var recorded = Assert.IsType<TenantRegistered>(SingleEvent(response.Changes));
            Assert.InRange(recorded.OccurredAt, before, DateTimeOffset.UtcNow);
            Assert.Equal(_data.TenantId, recorded.TenantId);
            Assert.Equal(TestData.TenantName, recorded.Name);
            Assert.Equal(_data.SeedScriptUserId, recorded.InitiatedBy);
        });
    }

    [Fact]
    public async Task RegisterTenant_AgainRecordsNothing()
    {
        _data.SignInAsSeedScript();
        await Given(_data.TenantRegistered());

        await When(() => Tenant.RegisterTenantAsync(new RegisterTenantCommand(TestData.TenantName)));

        Then<RegisterTenantResponse>(response => Assert.Empty(response.Changes));
        await ThenNoChanges();
    }

    [Fact]
    public async Task RegisterTenant_AllowsTheTenantAdmin()
    {
        var adminId = _data.SignInAs(UserRoles.TenantAdmin);
        await Given();

        await When(() => Tenant.RegisterTenantAsync(new RegisterTenantCommand(TestData.TenantName)));

        Then<RegisterTenantResponse>(response =>
            Assert.Equal(adminId, Assert.IsType<TenantRegistered>(SingleEvent(response.Changes)).InitiatedBy));
    }

    [Fact]
    public async Task RegisterTenant_RejectsAUserWhoIsNotTheTenantAdmin()
    {
        _data.SignInAs(UserRoles.ClientServicesDirector);
        await Given();

        await When(() => Tenant.RegisterTenantAsync(new RegisterTenantCommand(TestData.TenantName)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.PermissionDenied, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task RegisterTenant_RejectsAnEmptyName()
    {
        _data.SignInAsSeedScript();
        await Given();

        await When(() => Tenant.RegisterTenantAsync(new RegisterTenantCommand(" ")));

        ThenError<ValidationError>(error =>
            Assert.Equal(nameof(RegisterTenantCommand.Name), Assert.Single(error.Entries).Target));
        await ThenNoChanges();
    }

    [Fact]
    public async Task RegisterTenant_RejectsAGrainNotKeyedDefault()
    {
        _data.SignInAsSeedScript();

        var result = await Cluster.GrainFactory.GetGrain<ITenantGrain>(TenantKey.Create(_data.TenantId, "other"))
            .RegisterTenantAsync(new RegisterTenantCommand(TestData.TenantName));

        Assert.Equal(ErrorCodes.InvalidArgument, result.Error.Code);
    }

    [Fact]
    public async Task RegisterTenant_RejectsAnUnauthenticatedCaller()
    {
        TestData.SignOut();

        // Orleans Identity rejects the call before it reaches the grain, so this calls the grain directly instead of using When.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Tenant.RegisterTenantAsync(new RegisterTenantCommand(TestData.TenantName)));
    }

    [Fact]
    public async Task IsRegistered_IsNotFoundUntilTheTenantIsRegistered()
    {
        _data.SignInAsSeedScript();

        var before = await Tenant.IsRegisteredAsync();
        await Tenant.RegisterTenantAsync(new RegisterTenantCommand(TestData.TenantName));
        var after = await Tenant.IsRegisteredAsync();

        Assert.Equal(ErrorCodes.NotFound, before.Error.Code);
        Assert.True(after.IsSuccess);
    }

    private static object SingleEvent(IReadOnlyList<IChange> changes) => Assert.IsType<Change>(Assert.Single(changes)).Event;
}
