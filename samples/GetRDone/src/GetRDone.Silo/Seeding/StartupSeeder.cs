using Continuum.CSharpFunctionalExtensions;

using GetRDone.Organizations.Abstractions.ClientAggregate;
using GetRDone.Organizations.Abstractions.TenantAggregate;
using GetRDone.Organizations.Abstractions.UserAggregate;
using GetRDone.Organizations.Abstractions.VendorAggregate;
using GetRDone.SharedKernel;

using ManagedCode.Orleans.Identity.Core.Constants;

namespace GetRDone.Silo.Seeding;

/// <summary>
///     Registers the demo's tenant, client and vendor and adds their users (<see cref="DemoSeedData"/>) once the silo
///     has started, signed in as <see cref="AutomationUser.SeedScript"/>.
/// </summary>
/// <remarks>
///     Registering an organization or adding a user again records nothing, so the seeder runs on every start. It stops
///     at the first failure, since what follows depends on it, and logs it; the silo keeps running.
/// </remarks>
internal sealed partial class StartupSeeder(
    IGrainFactory grainFactory,
    IHostApplicationLifetime lifetime,
    ILogger<StartupSeeder> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!await WaitForStartAsync(stoppingToken))
        {
            return;
        }

        RequestContext.Set(OrleansIdentityConstants.USER_CLAIMS, AutomationUser.SeedScript.CreatePrincipal(DemoSeedData.TenantId));
        try
        {
            if (await SeedAsync())
            {
                LogSeeded(DemoSeedData.TenantId);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogSeedingThrew(exception, DemoSeedData.TenantId);
        }
        finally
        {
            RequestContext.Clear();
        }
    }

    private async Task<bool> WaitForStartAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource();
        using var onStarted = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        using var onStopping = stoppingToken.Register(() => started.TrySetCanceled());
        try
        {
            await started.Task;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<bool> SeedAsync()
    {
        if (!await RunAsync($"Registering tenant {DemoSeedData.TenantId}", grainFactory
                .GetTenantGrain(DemoSeedData.TenantId)
                .RegisterTenantAsync(new RegisterTenantCommand(DemoSeedData.TenantName))))
        {
            return false;
        }
        if (!await RunAsync($"Registering client {DemoSeedData.RiverbendBankAndTrustClientId}", grainFactory
                .GetGrain<IClientGrain>(DemoSeedData.RiverbendBankAndTrustClientId)
                .RegisterClientAsync(new RegisterClientCommand(DemoSeedData.RiverbendBankAndTrustName))))
        {
            return false;
        }
        if (!await RunAsync($"Registering vendor {DemoSeedData.NorthstarAppraisalGroupVendorId}", grainFactory
                .GetGrain<IVendorGrain>(DemoSeedData.NorthstarAppraisalGroupVendorId)
                .RegisterVendorAsync(new RegisterVendorCommand(
                    DemoSeedData.NorthstarAppraisalGroupName, DemoSeedData.NorthstarAppraisalGroupLicensedStates))))
        {
            return false;
        }

        foreach (var user in DemoSeedData.Users)
        {
            if (!await AddUserAsync(user))
            {
                return false;
            }
        }
        return true;
    }

    private Task<bool> AddUserAsync(DemoUser user)
    {
        var grain = grainFactory.GetGrain<IUserGrain>(user.UserId);
        var what = $"Adding user {user.UserId} ({user.DisplayName})";
        return user.Kind switch
        {
            OrganizationKind.Tenant => RunAsync(what, grain.AddTenantUserAsync(
                new AddTenantUserCommand(user.DisplayName, user.Title, user.Email, user.Roles, user.ReportsToUserId))),
            OrganizationKind.Client => RunAsync(what, grain.AddClientUserAsync(
                new AddClientUserCommand(user.OrganizationId, user.DisplayName, user.Title, user.Email, user.Roles, user.ReportsToUserId))),
            OrganizationKind.Vendor => RunAsync(what, grain.AddVendorUserAsync(
                new AddVendorUserCommand(user.OrganizationId, user.DisplayName, user.Title, user.Email, user.Roles, user.ReportsToUserId))),
            _ => throw new InvalidOperationException($"Unknown organization kind {user.Kind}.")
        };
    }

    private async Task<bool> RunAsync<T>(string what, Task<Result<T>> call)
    {
        var result = await call;
        if (result.IsFailure)
        {
            LogStepFailed(what, result.Error);
        }
        return result.IsSuccess;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded the demo data of tenant {TenantId}.")]
    private partial void LogSeeded(string tenantId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Seeding the demo data stopped. {What} failed: {Error}")]
    private partial void LogStepFailed(string what, Error error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Seeding the demo data of tenant {TenantId} threw.")]
    private partial void LogSeedingThrew(Exception exception, string tenantId);
}
