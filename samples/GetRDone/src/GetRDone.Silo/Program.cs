using Continuum.Hosting;
using Continuum.Hosting.Orleans;
using Continuum.Orleans.Hosting;
using Continuum.Streaming.Orleans;
using Continuum.TypeMapping;

using GetRDone.Email;
using GetRDone.Orders.Grains;
using GetRDone.Orders.Grains.Notifications;
using GetRDone.Orders.Grains.OrderAggregate;
using GetRDone.Orders.Grains.ReadModels;
using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Silo;
using GetRDone.Silo.Seeding;

using KurrentDB.Client;

using ManagedCode.Orleans.Identity.Server.Extensions;

using Orleans.Configuration;
using Orleans.Streams;

using Raven.Client.Documents;

const string CheckpointConnectionName = "checkpoints";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Aspire-provided resources: Azure Table storage for Orleans clustering and KurrentDB for event logs.
builder.AddKeyedAzureTableServiceClient("clustering");
builder.AddKeyedKurrentDBClient(GetRDoneStorage.DefaultConnectionName);

// The read models the Subscriptions Worker projects into RavenDB, which query grains such as UnassignedOrdersGrain read.
// The grain storage providers below build their own clients from the same connection string.
builder.AddRavenDBClient("ravendb-readmodels");

// Each grain's state document is named by its grain ID, in a collection named after its state type without "State".
builder.Services.AddRavenDBGrainStorageNaming();

builder.Services.AddDefaultTypeMapAttributeMappers(GetRDoneStorage.DefaultConnectionName, TypeMapKinds.DomainEvent | TypeMapKinds.Metadata);
builder.AddTypeMappedJsonGrainStorageSerializer(GetRDoneStorage.DefaultConnectionName, requireStoredType: true);

// Every tenant shares the default database for now. Give a tenant its own ConnectionName to move it to a dedicated one.
builder.Services.AddMultitenantKurrentDBBasedLogConsistencyProvider(GetRDoneStorage.EventLogProvider,
    (tenantId, options) => { },
    ob => ob.Configure(options => options.ConnectionName = GetRDoneStorage.DefaultConnectionName));

// The Orleans Identity grain filter evaluates [Authorize] attributes using ASP.NET Core authorization services.
builder.Services.AddAuthorization();

builder.Services.AddSingleton<IOrderPermissions, OrderPermissions>();
builder.Services.AddSingleton<IReadModelSeedData, SampleSeedData>();

// The notifications email over SMTP, which is Mailpit locally (the "mailpit" connection string).
builder.Services.AddSmtpEmailSender();

// Registers the demo's tenant, client and vendor and adds their users once the silo has started.
builder.Services.AddHostedService<StartupSeeder>();

// The emails link to GetRDone.Web, whose URL the AppHost passes as WEB_BASE_URL.
builder.Services.Configure<NotificationOptions>(options => options.WebBaseUrl = builder.Configuration["WEB_BASE_URL"]);

// Where the order projections' stream provider keeps its $all position. It is grain-backed, and the AppHost stores the
// checkpoint grain in the same RavenDB database as the projections, so the two are always kept or cleared together.
// A checkpoint kept without its projections would skip every event before it; projections kept without their checkpoint
// are rebuilt from the start of $all, skipping the events their watermarks show are already applied.
builder.AddSubscriptionCheckpointStore<ulong>(CheckpointConnectionName);

// Where the order reactions' stream provider keeps its $all position. A reaction runs a command, so it must never run
// again for an event it already handled: its checkpoint is durable, kept in KurrentDB with what the reactions produce.
// The stream providers below read every KurrentDB connection registered here, and the reactions keep each connection's
// checkpoint in its own database: a tenant with a dedicated database needs its client and checkpoint store registered too.
builder.AddKurrentDBCheckpointStore(GetRDoneStorage.DefaultConnectionName);

builder.UseOrleans(silo =>
{
    // The grain storage providers are configured by the AppHost: "Default" is memory storage, which holds the seeded
    // lookups (the journaled grains only need the KurrentDB log-consistency provider);
    // OrderProjections.StorageName and SubscriptionCheckpointGrain.StorageName are RavenDB.
    //silo.AddKurrentDBBasedLogConsistencyProviderAsDefault();
    silo.AddOrleansIdentity();
    silo.AddActivityPropagation();

    silo.AddTenantIsolation();

    // Reads the order streams from $all and delivers them, and the per-user client orders streams their events name as
    // stream targets, to the order projections' implicit subscriptions. See OrderProjections.
    silo.AddKurrentDBStreams(OrderProjections.ProviderName, configurator =>
    {
        configurator.ConfigureKurrentDB(ob => ob.Configure(options => options.Name = OrderProjections.ProviderName));
        // Every connection stores the same event types.
        configurator.Configure<KurrentDBDataAdapterOptions>(ob => ob.Configure(options => options.TypeMapperKey = GetRDoneStorage.DefaultConnectionName));
        configurator.UseAllStreamCatchupSubscription(ob => ob.Configure(options =>
        {
            options.Filter = StreamFilter.Prefix("order-");
            options.StartFromNow = false;
            options.CheckpointConnectionName = CheckpointConnectionName;
        }));
        // The projections only subscribe implicitly, so no pub/sub store is needed.
        configurator.ConfigureStreamPubSub(StreamPubSubType.ImplicitOnly);
    });

    // Reads the order number generator streams from $all and delivers the issued numbers, which name the order's stream
    // as a stream target, to the orders' implicit subscriptions. Its own provider and checkpoint keep the reactions from
    // ever being replayed with the projections. See OrderReactors.
    silo.AddKurrentDBStreams(OrderReactors.ProviderName, configurator =>
    {
        configurator.ConfigureKurrentDB(ob => ob.Configure(options => options.Name = OrderReactors.ProviderName));
        // Every connection stores the same event types.
        configurator.Configure<KurrentDBDataAdapterOptions>(ob => ob.Configure(options => options.TypeMapperKey = GetRDoneStorage.DefaultConnectionName));
        configurator.UseAllStreamCatchupSubscription(ob => ob.Configure(options =>
        {
            options.Filter = StreamFilter.Prefix("orderNumberGenerator-");
            // The first run starts from now; after that the checkpoint resumes where the reactions left off.
            options.StartFromNow = true;
        }));
        // The orders only subscribe implicitly, so no pub/sub store is needed.
        configurator.ConfigureStreamPubSub(StreamPubSubType.ImplicitOnly);
    });

    // Reads the order streams from $all and delivers each order's events to its notifiers' implicit subscriptions, such
    // as the New Order Notifier's. Like the order reactions, it has its own provider and a durable checkpoint, so a
    // notification is never sent again when the projections are rebuilt. See NotificationReactors.
    silo.AddKurrentDBStreams(NotificationReactors.ProviderName, configurator =>
    {
        configurator.ConfigureKurrentDB(ob => ob.Configure(options => options.Name = NotificationReactors.ProviderName));
        // Every connection stores the same event types.
        configurator.Configure<KurrentDBDataAdapterOptions>(ob => ob.Configure(options => options.TypeMapperKey = GetRDoneStorage.DefaultConnectionName));
        configurator.UseAllStreamCatchupSubscription(ob => ob.Configure(options =>
        {
            // "order-" doesn't match the order number generator's streams, "orderNumberGenerator-".
            options.Filter = StreamFilter.Prefix("order-");
            // The first run starts from now; after that the checkpoint resumes where the notifications left off.
            options.StartFromNow = true;
        }));
        // The notifiers only subscribe implicitly, so no pub/sub store is needed.
        configurator.ConfigureStreamPubSub(StreamPubSubType.ImplicitOnly);
    });
});

var app = builder.Build();

app.MapDefaultEndpoints();

// The query grains read the projections through their indexes, so create them before the silo takes calls.
await OrderProjectionIndexes.CreateAsync(app.Services.GetRequiredService<IDocumentStore>());

await app.RunAsync();
