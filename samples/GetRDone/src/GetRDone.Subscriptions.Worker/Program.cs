using Continuum.Hosting;
using Continuum.Hosting.Orleans;
using Continuum.Orleans.Hosting;
using Continuum.Streaming;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Configuration;
using Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions.Diagnostics;
using Continuum.TypeMapping;

using GetRDone.Orders.Automations.IssueOrderNumbers;
using GetRDone.Orders.Projections.RavenDB;
using GetRDone.Orders.Projections.RavenDB.FeePanel;
using GetRDone.Orders.Projections.RavenDB.ClientDashboard;
using GetRDone.Orders.Projections.RavenDB.StaffDashboard;
using GetRDone.Orders.Projections.RavenDB.UserDirectory;
using GetRDone.Orders.Projections.RavenDB.VendorDashboard;
using GetRDone.Subscriptions.Worker.Orders;

using Raven.Client.Documents;

// The connection name (and Aspire resource name) of the shared KurrentDB database, as in the Silo.
const string KurrentDBConnectionName = "kurrentdb";

// The connection name (and Aspire resource name) of the RavenDB read models database, as in the Silo.
const string RavenDBReadModelsConnectionName = "ravendb-readmodels";

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// The automations call the silo's grains as a cluster client. The client is registered before the subscriptions, so it
// has connected before they start.
builder.AddKeyedAzureTableServiceClient("clustering");
builder.UseOrleansClient(client => client.AddActivityPropagation());

// The subscriptions read the events from KurrentDB with the same type mapping the silo stores them with. Each runs once on
// every KurrentDB connection registered here, with its own handler, so the handlers are scoped. The automations keep their
// checkpoints in the database they read, since what they produce is stored there: a tenant with a dedicated database needs
// its connection's client and checkpoint store registered here too.
builder.AddKeyedKurrentDBClient(KurrentDBConnectionName);
builder.Services.AddDefaultTypeMapAttributeMappers(KurrentDBConnectionName, TypeMapKinds.DomainEvent | TypeMapKinds.Metadata);
builder.AddTypeMappedJsonGrainStorageSerializer(KurrentDBConnectionName, requireStoredType: true);
builder.AddKurrentDBCheckpointStore(KurrentDBConnectionName);

builder.Services.AddHealthChecks().AddKurrentDBCatchupSubscriptions();
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddMeter(KurrentDBCatchupSubscriptionMetrics.MeterName))
    .WithTracing(tracing => tracing.AddSource(KurrentDBCatchupSubscriptionTracing.ActivitySourceName));

// The order number automations. Each order assigns itself the number it was issued, reacting in the silo.
builder.Services.AddScoped<OrderNumberIssuer>();
AddSubscription(OrderNumberIssuerSubscription.Info);

// The projections into the RavenDB read models database. Each saves its checkpoint there with every batch, so its
// subscription's checkpoint store reads that same checkpoint. The silo, which queries them, creates their indexes.
builder.AddRavenDBClient(RavenDBReadModelsConnectionName);
builder.Services.AddKeyedSingleton<ICheckpointStore<ulong>>(RavenDBReadModelsConnectionName,
    (services, _) => new RavenDBCheckpointStore(services.GetRequiredService<IDocumentStore>()));
builder.Services.AddScoped<StaffDashboardProjection>();
AddSubscription(StaffDashboardProjectionSubscription.Info, RavenDBReadModelsConnectionName);
builder.Services.AddScoped<VendorDashboardProjection>();
AddSubscription(VendorDashboardProjectionSubscription.Info, RavenDBReadModelsConnectionName);
builder.Services.AddScoped<ClientDashboardProjection>();
AddSubscription(ClientDashboardProjectionSubscription.Info, RavenDBReadModelsConnectionName);
builder.Services.AddScoped<UserDirectoryProjection>();
AddSubscription(UserDirectoryProjectionSubscription.Info, RavenDBReadModelsConnectionName);
builder.Services.AddScoped<FeePanelProjection>();
AddSubscription(FeePanelProjectionSubscription.Info, RavenDBReadModelsConnectionName);

var app = builder.Build();

app.MapDefaultEndpoints();

app.Run();

void AddSubscription(KurrentDBAllStreamCatchupSubscriptionInfo subscriptionInfo, string? checkpointConnectionName = null)
{
    builder.Services.Configure<KurrentDBCatchupSubscriptionOptions>(subscriptionInfo.Name, options =>
    {
        // Every connection stores the same event types.
        options.TypeMapperKey = KurrentDBConnectionName;
        options.CheckpointConnectionName = checkpointConnectionName;
    });
    builder.AddKurrentDBAllStreamCatchupSubscription(subscriptionInfo);
}
