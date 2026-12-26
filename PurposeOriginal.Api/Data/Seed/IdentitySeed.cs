using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Domain.Users;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Data.Seed;

/// <summary>
/// Creates the MVP roles and, if no Super admin exists, the first one from Seed__AdminEmail / Seed__AdminPassword.
/// Seed__ResetAdminPassword=true for one restart resets that account's password.
/// </summary>
public static class IdentitySeed
{
    public static async Task RunAsync(IServiceProvider services, CancellationToken ct = default)
    {
        var roleManager = services.GetRequiredService<RoleManager<Role>>();
        var userManager = services.GetRequiredService<UserManager<User>>();
        var options = services.GetRequiredService<IOptions<SeedOptions>>().Value;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(IdentitySeed));

        foreach (var name in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(name))
                await roleManager.CreateAsync(new Role(name));
        }

        if (string.IsNullOrWhiteSpace(options.AdminEmail) || string.IsNullOrWhiteSpace(options.AdminPassword))
        {
            var superAdmins = await userManager.GetUsersInRoleAsync(Roles.SuperAdmin);
            if (superAdmins.Count == 0)
                logger.LogWarning("No Super admin exists and Seed:AdminEmail / Seed:AdminPassword are not set. Nobody can sign in yet.");
            return;
        }

        var email = options.AdminEmail.Trim();
        var existing = await userManager.FindByEmailAsync(email);

        if (existing is null)
        {
            var superAdmins = await userManager.GetUsersInRoleAsync(Roles.SuperAdmin);
            if (superAdmins.Count > 0)
                return;   // a Super admin already exists under another email; the seed only creates the first one

            var user = new User
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FirstName = options.AdminFirstName,
                LastName = options.AdminLastName,
                MustChangePassword = true,
            };
            ThrowIfFailed(await userManager.CreateAsync(user, options.AdminPassword), "create the Super admin");
            ThrowIfFailed(await userManager.AddToRoleAsync(user, Roles.SuperAdmin), "assign the SuperAdmin role");
            logger.LogInformation("Seeded the first Super admin account.");
            return;
        }

        if (options.ResetAdminPassword)
        {
            var token = await userManager.GeneratePasswordResetTokenAsync(existing);
            ThrowIfFailed(await userManager.ResetPasswordAsync(existing, token, options.AdminPassword), "reset the Super admin password");
            existing.MustChangePassword = true;
            existing.IsActive = true;
            await userManager.UpdateAsync(existing);
            await userManager.SetLockoutEndDateAsync(existing, null);
            await userManager.ResetAccessFailedCountAsync(existing);
            if (!await userManager.IsInRoleAsync(existing, Roles.SuperAdmin))
                await userManager.AddToRoleAsync(existing, Roles.SuperAdmin);
            logger.LogWarning("Super admin password was reset from Seed:ResetAdminPassword. Turn the setting off again.");
        }
    }

    private static void ThrowIfFailed(IdentityResult result, string action)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Could not {action}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
