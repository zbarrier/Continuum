using GetRDone.Orders.Grains.Tests.Data;
using GetRDone.Orders.Projections.RavenDB;

using Raven.Client.Documents;
using Raven.Client.Documents.Operations.Indexes;
using Raven.Client.ServerWide;
using Raven.Client.ServerWide.Operations;

using Testcontainers.RavenDb;

namespace GetRDone.Orders.Grains.Tests;

/// <summary>
///     The RavenDB read models database of the tests, in a container started the first time a test asks for it and shared
///     by every test of the run (Testcontainers removes it when the run ends), with the test tenant's
///     <see cref="TestOrganizations"/> in its user directory and fee panel. Tests that use it share its data, so each
///     checks only the orders it projects.
/// </summary>
public static class RavenDBTestServer
{
    /// <summary>The image the AppHost runs, so the tests run against the same server.</summary>
    private const string Image = "ravendb/ravendb:7.2-latest";

    private static readonly Lazy<Task<IDocumentStore>> Store = new(StartAsync);

    /// <summary>The database, with the projections' indexes, which the tests project into.</summary>
    public static Task<IDocumentStore> GetStoreAsync() => Store.Value;

    /// <summary>
    ///     A new store on the same database, for a test silo, whose service provider disposes it when the silo stops; the
    ///     store of <see cref="GetStoreAsync"/> stays open for the rest of the run.
    /// </summary>
    public static async Task<IDocumentStore> OpenSiloStoreAsync()
    {
        var store = await GetStoreAsync();
        return new DocumentStore { Urls = store.Urls, Database = store.Database }.Initialize();
    }

    /// <summary>Waits until every index of the database includes every document saved so far.</summary>
    public static async Task WaitForIndexesAsync()
    {
        var store = await GetStoreAsync();
        var indexNames = await store.Maintenance.SendAsync(new GetIndexNamesOperation(0, int.MaxValue));
        using var session = store.OpenAsyncSession();
        foreach (var indexName in indexNames)
        {
            await session.Advanced.AsyncDocumentQuery<object>(indexName)
                .WaitForNonStaleResults(TimeSpan.FromSeconds(30))
                .Take(0)
                .ToListAsync();
        }
    }

    private static async Task<IDocumentStore> StartAsync()
    {
        var container = new RavenDbBuilder(Image).Build();
        await container.StartAsync();

        var store = new DocumentStore { Urls = [container.GetConnectionString()], Database = "readmodels" }.Initialize();
        await store.Maintenance.Server.SendAsync(new CreateDatabaseOperation(new DatabaseRecord(store.Database)));
        await OrderProjectionIndexes.CreateAsync(store);
        await TestOrganizations.ProjectAsync(store);
        return store;
    }
}
