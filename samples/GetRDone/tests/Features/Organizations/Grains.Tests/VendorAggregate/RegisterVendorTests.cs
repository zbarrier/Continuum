using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.Domain.Orleans.TestHarness;

using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.Organizations.Grains.VendorAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.Tests.VendorAggregate;

/// <summary>Given/When/Then tests for registering a vendor. Each test uses a new tenant.</summary>
public sealed class RegisterVendorTests
    : EventDrivenGrainTestHarness<IVendorGrain, VendorGrain, VendorState, VendorEvent>, IClassFixture<OrganizationsCluster>
{
    private readonly TestData _data;

    public RegisterVendorTests(OrganizationsCluster fixture) : this(fixture, new TestData()) { }

    private RegisterVendorTests(OrganizationsCluster fixture, TestData data) : base(fixture.Cluster, data.VendorId) => _data = data;

    private IVendorGrain Vendor => Cluster.GrainFactory.GetGrain<IVendorGrain>(GrainId);

    [Fact]
    public async Task RegisterVendor_RecordsTheVendorRegistered()
    {
        var before = DateTimeOffset.UtcNow;
        _data.SignInAsSeedScript();
        await Given();

        await When(() => Vendor.RegisterVendorAsync(new RegisterVendorCommand(TestData.VendorName, ["VA", "MD", "VA"])));

        Then<RegisterVendorResponse>(response =>
        {
            Assert.Equal(1, response.Version);
            var recorded = Assert.IsType<VendorRegistered>(SingleEvent(response.Changes));
            Assert.InRange(recorded.OccurredAt, before, DateTimeOffset.UtcNow);
            Assert.Equal(_data.VendorId, recorded.VendorId);
            Assert.Equal(TestData.VendorName, recorded.Name);
            Assert.Equal(["VA", "MD"], recorded.LicensedStates);
            Assert.Equal(_data.SeedScriptUserId, recorded.InitiatedBy);
        });
    }

    [Fact]
    public async Task RegisterVendor_AgainRecordsNothing()
    {
        _data.SignInAsSeedScript();
        await Given(_data.VendorRegistered());

        await When(() => Vendor.RegisterVendorAsync(new RegisterVendorCommand(TestData.VendorName, ["VA"])));

        Then<RegisterVendorResponse>(response => Assert.Empty(response.Changes));
        await ThenNoChanges();
    }

    [Fact]
    public async Task RegisterVendor_RejectsAUserWhoIsNotTheTenantAdmin()
    {
        _data.SignInAs(UserRoles.Vendor);
        await Given();

        await When(() => Vendor.RegisterVendorAsync(new RegisterVendorCommand(TestData.VendorName, ["VA"])));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.PermissionDenied, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task RegisterVendor_RejectsAnUnknownState()
    {
        _data.SignInAsSeedScript();
        await Given();

        await When(() => Vendor.RegisterVendorAsync(new RegisterVendorCommand(TestData.VendorName, ["VA", "XX"])));

        ThenError<ValidationError>(error => Assert.Equal("LicensedStates[1]", Assert.Single(error.Entries).Target));
        await ThenNoChanges();
    }

    private static object SingleEvent(IReadOnlyList<IChange> changes) => Assert.IsType<Change>(Assert.Single(changes)).Event;
}
