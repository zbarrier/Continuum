using Continuum.Hosting;
using Continuum.TypeMapping;

using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.Silo.Seeding;
using GetRDone.SharedKernel;

using ManagedCode.Orleans.Identity.Core.Constants;
using ManagedCode.Orleans.Identity.Server.Extensions;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Orleans.TestingHost;

namespace GetRDone.Silo.Tests.Seeding;

public sealed class SeedingSiloConfigurator : ISiloConfigurator
{
    public void Configure(ISiloBuilder siloBuilder)
    {
        siloBuilder.AddMemoryGrainStorageAsDefault();
        siloBuilder.AddLogStorageBasedLogConsistencyProvider("EventLog");
        siloBuilder.AddOrleansIdentity();
        siloBuilder.AddTenantIsolation();
        siloBuilder.Services.AddDefaultTypeMapAttributeMappers("kurrentdb", TypeMapKinds.DomainEvent);
    }
}

/// <summary>A test silo with the organizations' grains and the silo's tenant isolation, to run the startup seeder against.</summary>
public sealed class SeedingCluster : IAsyncLifetime
{
    public TestCluster Cluster { get; } = new TestClusterBuilder(1)
        .AddSiloBuilderConfigurator<SeedingSiloConfigurator>()
        .Build();

    public async ValueTask InitializeAsync() => await Cluster.DeployAsync();
    public async ValueTask DisposeAsync() => await Cluster.StopAllSilosAsync();
}

/// <summary>
///     Tests that <see cref="StartupSeeder"/> registers the demo's organizations and adds every <see cref="DemoSeedData"/>
///     user, which also checks the seed data is valid and lists each user after the user they report to.
/// </summary>
public sealed class StartupSeederTests(SeedingCluster fixture) : IClassFixture<SeedingCluster>
{
    [Fact]
    public async Task Seeding_RegistersTheOrganizationsAndAddsEveryUser_AndCanRunAgain()
    {
        var firstRun = await SeedAsync();
        var secondRun = await SeedAsync();

        Assert.Empty(firstRun.Errors);
        Assert.Empty(secondRun.Errors);

        RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, AutomationUser.SeedScript.CreatePrincipal(DemoSeedData.TenantId));
        var grains = fixture.Cluster.GrainFactory;
        Assert.True((await grains.GetTenantGrain(DemoSeedData.TenantId).IsRegisteredAsync()).IsSuccess);
        Assert.True((await grains.GetGrain<IClientGrain>(DemoSeedData.RiverbendBankAndTrustClientId).IsRegisteredAsync()).IsSuccess);
        Assert.True((await grains.GetGrain<IVendorGrain>(DemoSeedData.NorthstarAppraisalGroupVendorId).IsRegisteredAsync()).IsSuccess);
        foreach (var user in DemoSeedData.Users)
        {
            var details = await grains.GetGrain<IUserGrain>(user.UserId).GetUserAsync();
            Assert.True(details.IsSuccess, $"{user.DisplayName} was not added.");
            Assert.Equivalent(
                new UserDetails(user.UserId, user.Kind, user.OrganizationId, user.DisplayName, user.Title, user.Email, user.Roles,
                    user.ReportsToUserId),
                details.Value, strict: true);
        }
    }

    [Fact]
    public void DemoSeedData_IncludesTheSeedScriptAndEveryAutomation()
    {
        string[] automations =
        [
            AutomationUser.SeedScript.GetTenantUserId(DemoSeedData.TenantId),
            AutomationUser.OrderNumberAssigner.GetTenantUserId(DemoSeedData.TenantId),
            AutomationUser.NewOrderNotifier.GetTenantUserId(DemoSeedData.TenantId),
            AutomationUser.DocumentRequestNotifier.GetTenantUserId(DemoSeedData.TenantId),
            AutomationUser.DescriptionOfWorkApprovalNotifier.GetTenantUserId(DemoSeedData.TenantId),
            AutomationUser.DescriptionOfWorkApprovedNotifier.GetTenantUserId(DemoSeedData.TenantId),
            AutomationUser.VendorAssignmentNotifier.GetTenantUserId(DemoSeedData.TenantId),
            AutomationUser.ReportDeliveredNotifier.GetTenantUserId(DemoSeedData.TenantId),
            AutomationUser.OrderShippedNotifier.GetTenantUserId(DemoSeedData.TenantId)
        ];

        Assert.Subset(DemoSeedData.Users.Select(user => user.UserId).ToHashSet(), automations.ToHashSet());
    }

    private async Task<RecordingLogger> SeedAsync()
    {
        var logger = new RecordingLogger();
        using var seeder = new StartupSeeder(fixture.Cluster.Client, new StartedLifetime(), logger);
        await seeder.StartAsync(TestContext.Current.CancellationToken);
        await seeder.ExecuteTask!;
        return logger;
    }

    /// <summary>An application that has already started, so the seeder seeds right away.</summary>
    private sealed class StartedLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted { get; } = new(canceled: true);
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    private sealed class RecordingLogger : ILogger<StartupSeeder>
    {
        public List<string> Errors { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
            {
                Errors.Add(formatter(state, exception) + exception);
            }
        }
    }
}
