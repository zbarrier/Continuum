using Continuum.CSharpFunctionalExtensions;

using Continuum.Orleans.Tenancy;

using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.Tests.UserAggregate;

/// <summary>Given/When/Then tests for adding a user to a client.</summary>
public sealed class AddClientUserTests(OrganizationsCluster fixture) : UserGrainTests(fixture)
{
    [Fact]
    public async Task AddClientUser_RecordsTheClientUserAdded()
    {
        var before = DateTimeOffset.UtcNow;
        Data.SignInAsSeedScript();
        await GivenClientRegistered();
        var managerId = await GivenOtherUser(id => Data.ClientUserAdded(id));

        await When(() => User.AddClientUserAsync(Command(Data.ClientId, managerId)));

        Then<AddClientUserResponse>(response =>
        {
            Assert.Equal(1, response.Version);
            var recorded = Assert.IsType<ClientUserAdded>(SingleEvent(response.Changes));
            Assert.InRange(recorded.OccurredAt, before, DateTimeOffset.UtcNow);
            Assert.Equivalent(new
            {
                UserId = GrainId,
                Data.ClientId,
                DisplayName = "Alex Rivera",
                Title = "Loan Officer",
                Email = "alex.rivera@riverbendbank.example",
                Roles = new[] { UserRoles.ClientLoanOfficer },
                ReportsToUserId = managerId,
                InitiatedBy = Data.SeedScriptUserId,
                recorded.OccurredAt
            }, recorded, strict: true);
        });
    }

    [Fact]
    public async Task AddClientUser_AgainRecordsNothing()
    {
        Data.SignInAsSeedScript();
        await Given(Data.ClientUserAdded(GrainId));

        await When(() => User.AddClientUserAsync(Command(Data.ClientId, reportsToUserId: null)));

        Then<AddClientUserResponse>(response => Assert.Empty(response.Changes));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddClientUser_RejectsAUserOfAnotherClient()
    {
        Data.SignInAsSeedScript();
        await GivenClientRegistered(Data.OtherClientId);
        await Given(Data.ClientUserAdded(GrainId));

        await When(() => User.AddClientUserAsync(Command(Data.OtherClientId, reportsToUserId: null)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.AlreadyExists, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddClientUser_RejectsAClientThatIsNotRegistered()
    {
        Data.SignInAsSeedScript();
        await Given();

        await When(() => User.AddClientUserAsync(Command(Data.ClientId, reportsToUserId: null)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddClientUser_RejectsAnUnknownUserToReportTo()
    {
        Data.SignInAsSeedScript();
        await GivenClientRegistered();

        await When(() => User.AddClientUserAsync(Command(Data.ClientId, Data.NewUserId())));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddClientUser_RejectsReportingToATenantUser()
    {
        Data.SignInAsSeedScript();
        await GivenClientRegistered();
        var tenantUserId = await GivenOtherUser(id => Data.TenantUserAdded(id));

        await When(() => User.AddClientUserAsync(Command(Data.ClientId, tenantUserId)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddClientUser_RejectsReportingToAUserOfAnotherClient()
    {
        Data.SignInAsSeedScript();
        await GivenClientRegistered();
        var otherClientUserId = await GivenOtherUser(id => Data.ClientUserAdded(id, Data.OtherClientId));

        await When(() => User.AddClientUserAsync(Command(Data.ClientId, otherClientUserId)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.InvalidArgument, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task AddClientUser_RejectsAClientOfAnotherTenant()
    {
        Data.SignInAsSeedScript();
        await GivenClientRegistered();

        await When(() => User.AddClientUserAsync(Command(TenantKey.Create("other", "c8e41a7d"), reportsToUserId: null)));

        ThenError<ValidationError>(error =>
            Assert.Equal(nameof(AddClientUserCommand.ClientId), Assert.Single(error.Entries).Target));
        await ThenNoChanges();
    }

    private static AddClientUserCommand Command(string clientId, string? reportsToUserId) => new(
        clientId, "Alex Rivera", "Loan Officer", "alex.rivera@riverbendbank.example", [UserRoles.ClientLoanOfficer], reportsToUserId);
}
