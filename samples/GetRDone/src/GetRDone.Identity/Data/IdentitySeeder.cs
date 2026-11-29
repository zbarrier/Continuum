using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GetRDone.Identity.Data;

/// <summary>Applies EF migrations and, in Development, seeds the roles and demo users.</summary>
/// <remarks>
///     The demo users are the event model's people and service accounts of tenant <c>summit</c>. The silo's startup seeder
///     adds the same users, with the same IDs, to the Organizations feature (GetRDone.Silo.Seeding.DemoSeedData), and the
///     silo and worker sign the automations in with the service accounts' IDs (GetRDone.SharedKernel.AutomationUser); keep
///     them in sync.
/// </remarks>
public static class IdentitySeeder
{
    public const string DemoTenant = "summit";
    public const string DemoPassword = "Pass123$";

    /// <summary>The people of the demo, who sign in with <see cref="DemoPassword"/>.</summary>
    private static readonly DemoUser[] People =
    [
        new("10007e53-5c4c-4ebc-a08f-dd550d5ba48f", "claire.hollis@summitvaluation.example", "Claire Hollis", GetRDoneRoles.TenantAdmin),
        new("3005c2d8-6e1f-4a7b-9c3d-5e8f1a2b4c6d", "sam.reed@summitvaluation.example", "Sam Reed", GetRDoneRoles.ClientServicesDirector),
        new("10479dae-c071-4fbc-b8eb-f74fcf02ffe0", "dwhitfield@summitvaluation.example", "Dana Whitfield",
            GetRDoneRoles.ClientServicesManager),
        new("10426290-360c-4945-ae6b-0eeeac3ce1d4", "jpierce@summitvaluation.example", "Jordan Pierce",
            GetRDoneRoles.ClientServiceSpecialist),
        new("7301fd69-bc6d-4b1a-96c9-f41b50075257", "robert.sinclair@riverbendbank.example", "Robert Sinclair", GetRDoneRoles.Client),
        new("7304a1f2-3c5d-4e6f-8a9b-0c1d2e3f4a5b", "alex.rivera@riverbendbank.example", "Alex Rivera", GetRDoneRoles.Client),
        new("7305084f-fa8c-40b6-94e6-b217bd7cd32f", "tbrooks@riverbendbank.example", "Taylor Brooks", GetRDoneRoles.Client),
        // Mark works for a vendor on the tenant's own list, so he belongs to the tenant.
        new("5701c3e9-2a4b-4c6d-8e0f-1a2b3c4d5e6f", "mark@northstarappraisal.example", "Mark Nolan", GetRDoneRoles.Vendor)
    ];

    /// <summary>The service accounts the startup seeder and the automations run as.</summary>
    private static readonly DemoUser[] ServiceAccounts =
    [
        Automation("0a1b2c00-4c2d-4e6f-9a8b-0c1d2e3f4a5b", "seed-script@summitvaluation.example", "Seed Script"),
        Automation("0a1b2c01-5d3e-4f7a-8b9c-1d2e3f4a5b6c", "order-number-assigner@summitvaluation.example", "Order Number Assigner"),
        Automation("0a1b2c02-6e4f-4a8b-9c0d-2e3f4a5b6c7d", "new-order-notifier@summitvaluation.example", "New Order Notifier"),
        Automation("0a1b2c03-7f5a-4b9c-8d1e-3f4a5b6c7d8e", "document-request-notifier@summitvaluation.example", "Document Request Notifier"),
        Automation("0a1b2c04-8a6b-4c0d-9e2f-4a5b6c7d8e9f", "dow-approval-notifier@summitvaluation.example",
            "Description of Work Approval Notifier"),
        Automation("0a1b2c05-9b7c-4d1e-8f3a-5b6c7d8e9f0a", "dow-approved-notifier@summitvaluation.example",
            "Description of Work Approved Notifier"),
        Automation("0a1b2c06-ac8d-4e2f-9a4b-6c7d8e9f0a1b", "vendor-assignment-notifier@summitvaluation.example", "Vendor Assignment Notifier"),
        Automation("0a1b2c07-bd9e-4f3a-8b5c-7d8e9f0a1b2c", "report-delivered-notifier@summitvaluation.example", "Report Delivered Notifier"),
        Automation("0a1b2c08-ce0f-4a4b-9c6d-8e9f0a1b2c3d", "order-shipped-notifier@summitvaluation.example", "Order Shipped Notifier")
    ];

    public static async Task MigrateAndSeedAsync(IServiceProvider services, bool seedDemoUsers)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in GetRDoneRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                EnsureSucceeded(await roleManager.CreateAsync(new IdentityRole(role)));
            }
        }

        if (!seedDemoUsers)
        {
            return;
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var person in People)
        {
            await EnsureUserAsync(userManager, person.Email, person.DisplayName, person.Role, DemoTenant, person.UserId);
        }
        // Self-registered vendors are in the global vendor pool, not a tenant.
        await EnsureUserAsync(userManager, "vendor@getrdone.local", "Val Vendor", GetRDoneRoles.Vendor, tenantId: null);

        // The service accounts have no password, so nobody can sign in as them; the silo and the worker sign them in themselves.
        foreach (var account in ServiceAccounts)
        {
            await EnsureUserAsync(userManager, account.Email, account.DisplayName, account.Role, DemoTenant, account.UserId, password: null);
        }
    }

    /// <summary>
    ///     Creates the user with exactly <paramref name="role"/>, or gives an existing user that role in place of their others,
    ///     so a demo user whose role changed gets the new one without the database being reset.
    /// </summary>
    private static async Task EnsureUserAsync(UserManager<ApplicationUser> userManager, string email, string displayName, string role,
        string? tenantId, string? userId = null, string? password = DemoPassword)
    {
        if (await userManager.FindByEmailAsync(email) is { } existing)
        {
            var roles = await userManager.GetRolesAsync(existing);
            var otherRoles = roles.Where(item => item != role).ToArray();
            if (otherRoles.Length > 0)
            {
                EnsureSucceeded(await userManager.RemoveFromRolesAsync(existing, otherRoles));
            }
            if (!roles.Contains(role))
            {
                EnsureSucceeded(await userManager.AddToRoleAsync(existing, role));
            }
            return;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = displayName,
            TenantId = tenantId,
        };
        if (userId is not null)
        {
            user.Id = userId;
        }

        EnsureSucceeded(password is null
            ? await userManager.CreateAsync(user)
            : await userManager.CreateAsync(user, password));
        EnsureSucceeded(await userManager.AddToRoleAsync(user, role));
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }

    private static DemoUser Automation(string userId, string email, string displayName)
        => new(userId, email, displayName, GetRDoneRoles.Automation);

    private sealed record DemoUser(string UserId, string Email, string DisplayName, string Role);
}
