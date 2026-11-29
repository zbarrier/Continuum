using Continuum.CSharpFunctionalExtensions;

using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.Tests.UserAggregate;

/// <summary>Given/When/Then tests for adding a user to a vendor.</summary>
public sealed class AddVendorUserTests(OrganizationsCluster fixture) : UserGrainTests(fixture)
{
    [Fact]
    public async Task AddVendorUser_RecordsTheVendorUserAdded()
    {
        var before = DateTimeOffset.UtcNow;
        Data.SignInAsSeedScript();
        await GivenVendorRegistered();
        var managerId = await GivenOtherUser(id => Data.VendorUserAdded(id));

        await When(() => User.AddVendorUserAsync(Command(managerId)));

        Then<AddVendorUserResponse>(response =>
        {
            Assert.Equal(1, response.Version);
            var recorded = Assert.IsType<VendorUserAdded>(SingleEvent(response.Changes));
            Assert.InRange(recorded.OccurredAt, before, DateTimeOffset.UtcNow);
            Assert.Equivalent(new
            {
                UserId = GrainId,
                Data.VendorId,
                DisplayName = "Jordan Lee",
                Title = "Certified Residential Appraiser",
                Email = "jordan.lee@northstarappraisal.example",
                Roles = new[] { UserRoles.Vendor },
                ReportsToUserId = managerId,
                InitiatedBy = Data.SeedScriptUserId,
                recorded.OccurredAt
            }, recorded, strict: true);
        });
    }

    [Fact]
    public async Task AddVendorUser_AgainRecordsNothing()
    {
        Data.SignInAsSeedScript();
        await Given(Data.VendorUserAdded(GrainId));

        await When(() => User.AddVendorUserAsync(Command(reportsToUserId: null)));

        Then<AddVendorUserResponse>(response => Assert.Empty(response.Changes));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddVendorUser_RejectsAVendorThatIsNotRegistered()
    {
        Data.SignInAsSeedScript();
        await Given();

        await When(() => User.AddVendorUserAsync(Command(reportsToUserId: null)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddVendorUser_RejectsAnUnknownUserToReportTo()
    {
        Data.SignInAsSeedScript();
        await GivenVendorRegistered();

        await When(() => User.AddVendorUserAsync(Command(Data.NewUserId())));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddVendorUser_RejectsReportingToAClientUser()
    {
        Data.SignInAsSeedScript();
        await GivenVendorRegistered();
        var clientUserId = await GivenOtherUser(id => Data.ClientUserAdded(id));

        await When(() => User.AddVendorUserAsync(Command(clientUserId)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    private AddVendorUserCommand Command(string? reportsToUserId) => new(
        Data.VendorId, "Jordan Lee", "Certified Residential Appraiser", "jordan.lee@northstarappraisal.example", [UserRoles.Vendor],
        reportsToUserId);
}
