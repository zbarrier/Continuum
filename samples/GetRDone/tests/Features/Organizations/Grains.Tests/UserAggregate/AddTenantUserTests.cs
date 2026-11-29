using Continuum.CSharpFunctionalExtensions;

using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.Tests.UserAggregate;

/// <summary>Given/When/Then tests for adding a user to the tenant.</summary>
public sealed class AddTenantUserTests(OrganizationsCluster fixture) : UserGrainTests(fixture)
{
    [Fact]
    public async Task AddTenantUser_RecordsTheTenantUserAdded()
    {
        var before = DateTimeOffset.UtcNow;
        Data.SignInAsSeedScript();
        await GivenTenantRegistered();
        var managerId = await GivenOtherUser(id => Data.TenantUserAdded(id));

        await When(() => User.AddTenantUserAsync(Command(managerId)));

        Then<AddTenantUserResponse>(response =>
        {
            Assert.Equal(1, response.Version);
            var recorded = Assert.IsType<TenantUserAdded>(SingleEvent(response.Changes));
            Assert.InRange(recorded.OccurredAt, before, DateTimeOffset.UtcNow);
            Assert.Equivalent(new
            {
                UserId = GrainId,
                Data.TenantId,
                DisplayName = "Sam Reed",
                Title = "Client Services Director",
                Email = "sam.reed@summitvaluation.example",
                Roles = new[] { UserRoles.ClientServicesDirector },
                ReportsToUserId = managerId,
                InitiatedBy = Data.SeedScriptUserId,
                recorded.OccurredAt
            }, recorded, strict: true);
        });
    }

    [Fact]
    public async Task AddTenantUser_RecordsAUserWhoReportsToNobody()
    {
        Data.SignInAsSeedScript();
        await GivenTenantRegistered();

        await When(() => User.AddTenantUserAsync(Command(reportsToUserId: null)));

        Then<AddTenantUserResponse>(response =>
            Assert.Null(Assert.IsType<TenantUserAdded>(SingleEvent(response.Changes)).ReportsToUserId));
    }

    [Fact]
    public async Task AddTenantUser_AllowsTheTenantAdmin()
    {
        var adminId = Data.SignInAs(UserRoles.TenantAdmin);
        await GivenTenantRegistered();

        await When(() => User.AddTenantUserAsync(Command(reportsToUserId: null)));

        Then<AddTenantUserResponse>(response =>
            Assert.Equal(adminId, Assert.IsType<TenantUserAdded>(SingleEvent(response.Changes)).InitiatedBy));
    }

    [Fact]
    public async Task AddTenantUser_AgainRecordsNothing()
    {
        Data.SignInAsSeedScript();
        await Given(Data.TenantUserAdded(GrainId));

        await When(() => User.AddTenantUserAsync(Command(reportsToUserId: null)));

        Then<AddTenantUserResponse>(response => Assert.Empty(response.Changes));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddTenantUser_RejectsAUserOfAnotherOrganization()
    {
        Data.SignInAsSeedScript();
        await GivenTenantRegistered();
        await Given(Data.ClientUserAdded(GrainId));

        await When(() => User.AddTenantUserAsync(Command(reportsToUserId: null)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.AlreadyExists, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddTenantUser_RejectsATenantThatIsNotRegistered()
    {
        Data.SignInAsSeedScript();
        await Given();

        await When(() => User.AddTenantUserAsync(Command(reportsToUserId: null)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddTenantUser_RejectsAnUnknownUserToReportTo()
    {
        Data.SignInAsSeedScript();
        await GivenTenantRegistered();

        await When(() => User.AddTenantUserAsync(Command(Data.NewUserId())));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddTenantUser_RejectsReportingToAClientUser()
    {
        Data.SignInAsSeedScript();
        await GivenTenantRegistered();
        var clientUserId = await GivenOtherUser(id => Data.ClientUserAdded(id));

        await When(() => User.AddTenantUserAsync(Command(clientUserId)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddTenantUser_RejectsReportingToThemselves()
    {
        Data.SignInAsSeedScript();
        await GivenTenantRegistered();

        await When(() => User.AddTenantUserAsync(Command(GrainId)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddTenantUser_RejectsAUserWhoIsNotTheTenantAdmin()
    {
        Data.SignInAs(UserRoles.ClientServicesDirector);
        await GivenTenantRegistered();

        await When(() => User.AddTenantUserAsync(Command(reportsToUserId: null)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.PermissionDenied, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddTenantUser_RejectsInvalidDetails()
    {
        Data.SignInAsSeedScript();
        await GivenTenantRegistered();

        await When(() => User.AddTenantUserAsync(new AddTenantUserCommand(
            "", "Client Services Director", "not-an-email", [UserRoles.ClientServicesDirector, "Coordinator"], "not-a-user")));

        ThenError<ValidationError>(error => Assert.Equal(
            [
                nameof(AddTenantUserCommand.DisplayName),
                nameof(AddTenantUserCommand.Email),
                "Roles[1]",
                nameof(AddTenantUserCommand.ReportsToUserId)
            ],
            error.Entries.Select(entry => entry.Target)));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddTenantUser_RejectsAUserWithoutRoles()
    {
        Data.SignInAsSeedScript();
        await GivenTenantRegistered();

        await When(() => User.AddTenantUserAsync(new AddTenantUserCommand(
            "Sam Reed", "Client Services Director", "sam.reed@summitvaluation.example", [], null)));

        ThenError<ValidationError>(error =>
            Assert.Equal(nameof(AddTenantUserCommand.Roles), Assert.Single(error.Entries).Target));
    }

    [Fact]
    public async Task AddTenantUser_RejectsAnUnauthenticatedCaller()
    {
        TestData.SignOut();

        // Orleans Identity rejects the call before it reaches the grain, so this calls the grain directly instead of using When.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => User.AddTenantUserAsync(Command(reportsToUserId: null)));
    }

    private static AddTenantUserCommand Command(string? reportsToUserId) => new(
        "Sam Reed", "Client Services Director", "sam.reed@summitvaluation.example", [UserRoles.ClientServicesDirector], reportsToUserId);
}
