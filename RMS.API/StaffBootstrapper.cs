using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.API;

// Runs at every startup and must be idempotent. Never logs passwords or hashes.
//
// Development:      makes sure the "storekeeper" demo user exists.
// Other environments: (1) creates the first Admin from Bootstrap:AdminUsername /
//                     Bootstrap:AdminPassword when no non-demo active Admin exists,
//                     (2) only then deactivates the seeded demo accounts, and never
//                     if that would leave zero active Admins.
public static class StaffBootstrapper
{
    private static readonly string[] DemoUsernames = { "admin", "cashier", "waiter", "kitchen" };
    private static readonly Regex UsernamePattern = new("^[A-Za-z0-9._]{3,50}$");

    public static async Task RunAsync(
        IServiceProvider services, IHostEnvironment env, IConfiguration config, ILogger logger)
    {
        try
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RMSDbContext>();

            if (env.IsDevelopment())
                await EnsureDevStorekeeperAsync(db, config, logger);
            else
                await RunProductionAsync(db, config, logger);
        }
        catch (Exception ex)
        {
            // Typically: the AddStaffManagement migration has not been applied yet.
            logger.LogWarning(
                "Staff bootstrap skipped ({ErrorType}). Apply pending migrations and restart.",
                ex.GetType().Name);
        }
    }

    // Seeded demo rows are recognised structurally (original ids/usernames, never touched by
    // staff management), so no password material is needed to identify them.
    private static IQueryable<Staff> DemoAccounts(RMSDbContext db) =>
        db.Staff.Where(s => s.StaffID <= 4
            && DemoUsernames.Contains(s.Username)
            && s.CreatedAt == null
            && s.PasswordChangedAt == null);

    private static async Task RunProductionAsync(RMSDbContext db, IConfiguration config, ILogger logger)
    {
        var adminRoleId = await db.Roles
            .Where(r => r.RoleName == "Admin").Select(r => r.RoleID).FirstAsync();

        var demo = await DemoAccounts(db).ToListAsync();
        var demoIds = demo.Select(d => d.StaffID).ToList();

        var realActiveAdmins = await db.Staff.CountAsync(
            s => s.IsActive && s.RoleID == adminRoleId && !demoIds.Contains(s.StaffID));

        // (1) First admin from configuration — only when there is no real active Admin.
        if (realActiveAdmins == 0)
        {
            var username = config["Bootstrap:AdminUsername"]?.Trim();
            var password = config["Bootstrap:AdminPassword"];

            if (!string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(password))
            {
                var lower = username.ToLower();
                if (await db.Staff.AnyAsync(s => s.Username.ToLower() == lower))
                {
                    logger.LogWarning(
                        "Bootstrap admin was not created: Bootstrap:AdminUsername already exists. " +
                        "The existing account is left untouched.");
                }
                else if (!UsernamePattern.IsMatch(username) ||
                         PasswordPolicy.Validate(password, username) != null)
                {
                    logger.LogWarning(
                        "Bootstrap admin was not created: Bootstrap:AdminUsername or Bootstrap:AdminPassword " +
                        "does not meet the username/password rules.");
                }
                else
                {
                    db.Staff.Add(new Staff
                    {
                        Name = "Administrator",
                        Username = username,
                        RoleID = adminRoleId,
                        IsActive = true,
                        MustChangePassword = true,
                        CreatedAt = DateTime.UtcNow,
                        PasswordHash = PasswordHasher.Hash(password)
                    });
                    await db.SaveChangesAsync();
                    realActiveAdmins = 1;
                    logger.LogInformation(
                        "Bootstrap admin '{Username}' created; it must change its password at first sign-in.",
                        username);
                }
            }
        }

        // (2) Deactivate demo accounts — never if that would leave zero active Admins.
        var activeDemo = demo.Where(d => d.IsActive).ToList();
        if (activeDemo.Count == 0) return;

        var deactivate = config.GetValue("Bootstrap:DeactivateDemoAccounts", true);
        if (!deactivate)
        {
            logger.LogWarning(
                "{Count} demo account(s) are still active because Bootstrap:DeactivateDemoAccounts is false.",
                activeDemo.Count);
            return;
        }

        if (realActiveAdmins == 0)
        {
            logger.LogWarning(
                "Demo accounts are still active: there is no other active Admin to fall back on. " +
                "Set Bootstrap:AdminUsername and Bootstrap:AdminPassword (environment variables " +
                "Bootstrap__AdminUsername / Bootstrap__AdminPassword) and restart, then the demo " +
                "accounts will be deactivated automatically.");
            return;
        }

        foreach (var account in activeDemo) account.IsActive = false;
        await db.SaveChangesAsync();
        logger.LogInformation("Deactivated {Count} seeded demo account(s).", activeDemo.Count);
    }

    private static async Task EnsureDevStorekeeperAsync(RMSDbContext db, IConfiguration config, ILogger logger)
    {
        if (await db.Staff.AnyAsync(s => s.Username.ToLower() == "storekeeper")) return;

        var roleId = await db.Roles
            .Where(r => r.RoleName == "Storekeeper").Select(r => r.RoleID).FirstAsync();

        // Password comes from configuration (user-secrets key Bootstrap:DevStorekeeperPassword).
        // Without it the account gets a random password nobody knows; use the admin
        // reset-password endpoint to set one.
        var configured = config["Bootstrap:DevStorekeeperPassword"];
        var usable = !string.IsNullOrEmpty(configured) &&
                     PasswordPolicy.Validate(configured, "storekeeper") == null;
        var password = usable ? configured! : Guid.NewGuid().ToString("N");

        db.Staff.Add(new Staff
        {
            Name = "Storekeeper User",
            Username = "storekeeper",
            RoleID = roleId,
            IsActive = true,
            MustChangePassword = false,
            CreatedAt = DateTime.UtcNow,
            PasswordHash = PasswordHasher.Hash(password)
        });
        await db.SaveChangesAsync();

        logger.LogInformation(
            usable
                ? "Development 'storekeeper' user created with the password from Bootstrap:DevStorekeeperPassword."
                : "Development 'storekeeper' user created with a random password " +
                  "(Bootstrap:DevStorekeeperPassword is not set or too weak). " +
                  "Set it with an admin reset-password call.");
    }
}
