using Continuum.CSharpFunctionalExtensions;
using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.Domain.Orleans.TestHarness;

using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.Organizations.Grains.ClientAggregate;
using GetRDone.SharedKernel;

namespace GetRDone.Organizations.Grains.Tests.ClientAggregate;

/// <summary>Given/When/Then tests for registering a client. Each test uses a new tenant.</summary>
public sealed class RegisterClientTests
    : EventDrivenGrainTestHarness<IClientGrain, ClientGrain, ClientState, ClientEvent>, IClassFixture<OrganizationsCluster>
{
    private readonly TestData _data;

    public RegisterClientTests(OrganizationsCluster fixture) : this(fixture, new TestData()) { }

    private RegisterClientTests(OrganizationsCluster fixture, TestData data) : base(fixture.Cluster, data.ClientId) => _data = data;

    private IClientGrain Client => Cluster.GrainFactory.GetGrain<IClientGrain>(GrainId);

    [Fact]
    public async Task RegisterClient_RecordsTheClientRegistered()
    {
        var before = DateTimeOffset.UtcNow;
        _data.SignInAsSeedScript();
        await Given();

        await When(() => Client.RegisterClientAsync(new RegisterClientCommand(TestData.ClientName)));

        Then<RegisterClientResponse>(response =>
        {
            Assert.Equal(1, response.Version);
            var recorded = Assert.IsType<ClientRegistered>(SingleEvent(response.Changes));
            Assert.InRange(recorded.OccurredAt, before, DateTimeOffset.UtcNow);
            Assert.Equal(_data.ClientId, recorded.ClientId);
            Assert.Equal(TestData.ClientName, recorded.Name);
            Assert.Equal(_data.SeedScriptUserId, recorded.InitiatedBy);
        });
    }

    [Fact]
    public async Task RegisterClient_AgainRecordsNothing()
    {
        _data.SignInAsSeedScript();
        await Given(_data.ClientRegistered());

        await When(() => Client.RegisterClientAsync(new RegisterClientCommand(TestData.ClientName)));

        Then<RegisterClientResponse>(response => Assert.Empty(response.Changes));
        await ThenNoChanges();
    }

    [Fact]
    public async Task RegisterClient_RejectsAUserWhoIsNotTheTenantAdmin()
    {
        _data.SignInAs(UserRoles.ClientServicesDirector);
        await Given();

        await When(() => Client.RegisterClientAsync(new RegisterClientCommand(TestData.ClientName)));

        ThenError<RequestError>(error => Assert.Equal(ErrorCodes.PermissionDenied, error.Code));
        await ThenNoChanges();
    }

    [Fact]
    public async Task RegisterClient_RejectsANameThatIsTooLong()
    {
        _data.SignInAsSeedScript();
        await Given();

        await When(() => Client.RegisterClientAsync(new RegisterClientCommand(new string('x', 201))));

        ThenError<ValidationError>(error =>
            Assert.Equal(nameof(RegisterClientCommand.Name), Assert.Single(error.Entries).Target));
        await ThenNoChanges();
    }

    [Fact]
    public async Task IsRegistered_IsNotFoundUntilTheClientIsRegistered()
    {
        _data.SignInAsSeedScript();

        var before = await Client.IsRegisteredAsync();
        await Client.RegisterClientAsync(new RegisterClientCommand(TestData.ClientName));
        var after = await Client.IsRegisteredAsync();

        Assert.Equal(ErrorCodes.NotFound, before.Error.Code);
        Assert.True(after.IsSuccess);
    }

    private static object SingleEvent(IReadOnlyList<IChange> changes) => Assert.IsType<Change>(Assert.Single(changes)).Event;
}
