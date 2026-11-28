using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.StaffDashboard;

using Raven.Client.Documents;
using Raven.Client.ServerWide;
using Raven.Client.ServerWide.Operations;

using Testcontainers.RavenDb;

namespace GetRDone.Orders.Grains.Tests;

/// <summary>
///     The RavenDB read models database of the tests, in a container started the first time a test asks for it and shared
///     by every test of the run (Testcontainers removes it when the run ends). Tests that use it share its data, so each
///     checks only the orders it projects.
/// </summary>
public static class RavenDBTestServer
{
    /// <summary>The image the AppHost runs, so the tests run against the same server.</summary>
    private const string Image = "ravendb/ravendb:7.2-latest";

    private static readonly Lazy<Task<IDocumentStore>> Store = new(StartAsync);

    /// <summary>
    ///     The database, with the projections' indexes. Tests whose grains read it await this before calling them; the test
    ///     silo's <see cref="IDocumentStore"/> is this same store.
    /// </summary>
    public static Task<IDocumentStore> GetStoreAsync() => Store.Value;

    /// <summary>Waits until the projections' indexes include every document saved so far.</summary>
    public static async Task WaitForIndexesAsync()
    {
        var store = await GetStoreAsync();
        using var session = store.OpenAsyncSession();
        await session.Query<StaffDashboardOrder, UnassignedOrdersIndex>()
            .Customize(query => query.WaitForNonStaleResults(TimeSpan.FromSeconds(30)))
            .Take(0)
            .ToListAsync();
    }

    private static async Task<IDocumentStore> StartAsync()
    {
        var container = new RavenDbBuilder(Image).Build();
        await container.StartAsync();

        var store = new DocumentStore { Urls = [container.GetConnectionString()], Database = "readmodels" }.Initialize();
        await store.Maintenance.Server.SendAsync(new CreateDatabaseOperation(new DatabaseRecord(store.Database)));
        await OrderProjectionIndexes.CreateAsync(store);
        return store;
    }
}
