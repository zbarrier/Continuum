var builder = DistributedApplication.CreateBuilder(args);

// The data volume keeps the document files across AppHost restarts, with the orders in KurrentDB that point to them.
var storage = builder.AddAzureStorage("storage").RunAsEmulator(azurite => azurite.WithDataVolume());
var clustering = storage.AddTables("clustering");

// The files of supporting documents. The web app uploads them; orders record only their path.
var orderDocuments = storage.AddBlobContainer("order-documents");

// Not proxied, so Docker publishes the container directly as host 2113 -> container 2113 and the
// KurrentDB desktop app can always connect to esdb://localhost:2113?tls=false. The data volume keeps the events across
// AppHost restarts. The version is pinned to the one Continuum is tested against; Continuum needs 26.1 or later.
var kurrentdb = builder.AddKurrentDB("kurrentdb", port: 2113)
    .WithImageTag("26.2.3")
    .WithEndpoint("http", endpoint => endpoint.IsProxied = false)
    .WithDataVolume();

// Local SMTP capture for notification and account emails.
var mailpit = builder.AddMailPit("mailpit");

// ASP.NET Core Identity users for GetRDone.Identity. The data volume keeps users across AppHost restarts.
// Not proxied, so Docker publishes host 14330 -> container 1433 and SSMS can always connect to
// localhost,14330 (14330 avoids clashing with a locally installed SQL Server on 1433).
var identityDb = builder.AddSqlServer("sql", port: 14330)
    .WithEndpoint("tcp", endpoint => endpoint.IsProxied = false)
    .WithDataVolume()
    .AddDatabase("identitydb");

// The read models: the projection grains, their stream provider's checkpoint, and the documents the
// Subscriptions Worker projects with their checkpoints. RavenDB keeps each as a JSON document that can be browsed in
// RavenDB Studio at http://localhost:18080 (host 18080 -> container 8080, not proxied). The data volume keeps them across
// AppHost restarts. The resource (and connection) name says which store it is, since read models may be split across
// several databases; inside the RavenDB server the database is just "readmodels".
var ravendbReadModels = builder.AddRavenDB("ravendb")
    .WithEndpoint("http", endpoint => endpoint.Port = 18080)
    .WithDataVolume()
    .AddDatabase("ravendb-readmodels", databaseName: "readmodels", ensureCreated: true);

// A new cluster ID each run: the clustering table now outlives the AppHost, and a silo joining the previous run's
// cluster would wait on its dead silos. The service ID stays the same, since what Orleans and the providers keep, such
// as the stream providers' checkpoints, is keyed by it.
// "Default" is memory storage, since it only holds the lookups, which are seeded again on activation. The journaled
// grains read their events from KurrentDB and need no grain storage. A grain whose state must be kept
// names a provider of its own. The projections and their checkpoint share one database, so they are always kept or
// cleared together.
var orleans = builder.AddOrleans("getrdone")
    .WithServiceId("getrdone")
    .WithClusterId($"getrdone-{Guid.NewGuid():N}")
    .WithClustering(clustering)
    .WithMemoryGrainStorage("Default")
    .WithGrainStorage("Projections", ravendbReadModels)
    .WithGrainStorage("SubscriptionCheckpointStore", ravendbReadModels);

var identity = builder.AddProject<Projects.GetRDone_Identity>("identity")
    .WithReference(identityDb)
    .WithReference(mailpit)
    .WaitFor(identityDb);

var silo = builder.AddProject<Projects.GetRDone_Silo>("silo")
    .WithReference(orleans)
    .WithReference(kurrentdb)
    .WithReference(ravendbReadModels)
    .WithReference(mailpit)
    .WaitFor(kurrentdb)
    .WaitFor(ravendbReadModels)
    .WaitFor(clustering);

// Hosts the automations' and projections' KurrentDB catch-up subscriptions and calls the silo as a cluster client.
// Exactly one instance: a catch-up subscription doesn't share its work with other instances, so a second one would
// handle every event again. The projections write the RavenDB read models the silo's query grains read.
builder.AddProject<Projects.GetRDone_Subscriptions_Worker>("subscriptions-worker")
    .WithReplicas(1)
    .WithReference(orleans.AsClient())
    .WithReference(kurrentdb)
    .WithReference(ravendbReadModels)
    .WaitFor(silo);

var web = builder.AddProject<Projects.GetRDone_Web>("web")
    .WithExternalHttpEndpoints()
    .WithReference(orleans.AsClient())
    .WithReference(orderDocuments)
    .WithEnvironment("IDENTITY_URL", identity.GetEndpoint("https"))
    .WaitFor(silo)
    .WaitFor(identity)
    .WaitFor(orderDocuments);

identity.WithEnvironment("WEB_BASE_URL", web.GetEndpoint("https"));
silo.WithEnvironment("WEB_BASE_URL", web.GetEndpoint("https"));

builder.Build().Run();
