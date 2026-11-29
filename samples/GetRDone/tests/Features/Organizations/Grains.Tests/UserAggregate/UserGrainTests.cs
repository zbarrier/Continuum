using Continuum.Domain;
using Continuum.Domain.Orleans;
using Continuum.Domain.Orleans.TestHarness;

using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.Organizations.Grains.UserAggregate;

namespace GetRDone.Organizations.Grains.Tests.UserAggregate;

/// <summary>The harness for the user grain's tests. Each test uses a new user in a new tenant.</summary>
public abstract class UserGrainTests
    : EventDrivenGrainTestHarness<IUserGrain, UserGrain, UserState, UserEvent>, IClassFixture<OrganizationsCluster>
{
    protected UserGrainTests(OrganizationsCluster fixture) : this(fixture, new TestData()) { }

    private UserGrainTests(OrganizationsCluster fixture, TestData data) : base(fixture.Cluster, data.NewUserId()) => Data = data;

    protected TestData Data { get; }

    protected IUserGrain User => Cluster.GrainFactory.GetGrain<IUserGrain>(GrainId);

    protected Task GivenTenantRegistered() => GivenParticipant<ITenantGrain>(Data.TenantGrainId, Data.TenantRegistered());

    protected Task GivenClientRegistered(string? clientId = null)
        => GivenParticipant<IClientGrain>(clientId ?? Data.ClientId, Data.ClientRegistered(clientId));

    protected Task GivenVendorRegistered() => GivenParticipant<IVendorGrain>(Data.VendorId, Data.VendorRegistered());

    /// <summary>Sets up another user, such as the one the user under test reports to.</summary>
    /// <returns>The other user's ID.</returns>
    protected async Task<string> GivenOtherUser(Func<string, UserEvent> added)
    {
        var userId = Data.NewUserId();
        await GivenParticipant<IUserGrain>(userId, added(userId));
        return userId;
    }

    protected static object SingleEvent(IReadOnlyList<IChange> changes) => Assert.IsType<Change>(Assert.Single(changes)).Event;
}
