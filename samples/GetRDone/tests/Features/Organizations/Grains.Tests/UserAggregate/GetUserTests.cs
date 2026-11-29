using Continuum.CSharpFunctionalExtensions;

using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.Tests.UserAggregate;

/// <summary>Tests for reading a user, as the other grains do to check who a user is.</summary>
public sealed class GetUserTests(OrganizationsCluster fixture) : UserGrainTests(fixture)
{
    [Fact]
    public async Task GetUser_ReturnsWhoTheUserIsAndWhereTheyBelong()
    {
        Data.SignInAsSeedScript();
        var managerId = Data.NewUserId();
        await Given(Data.ClientUserAdded(GrainId, reportsToUserId: managerId));

        await WhenQuery(() => User.GetUserAsync());

        ThenQuery<UserDetails>(details => Assert.Equivalent(new UserDetails(
            GrainId, OrganizationKind.Client, Data.ClientId, "Robert Sinclair", "Chief Lending Officer",
            "robert.sinclair@riverbendbank.example", [UserRoles.ClientChiefLendingOfficer], managerId), details, strict: true));
    }

    [Fact]
    public async Task GetUser_IsNotFoundBeforeTheUserIsAdded()
    {
        Data.SignInAsSeedScript();
        await Given();

        await WhenQuery(() => User.GetUserAsync());

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.NotFound, error.Code));
    }
}
