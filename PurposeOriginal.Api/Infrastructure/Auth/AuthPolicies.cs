using Microsoft.AspNetCore.Authorization;
using PurposeOriginal.Api.Domain.Users;

namespace PurposeOriginal.Api.Infrastructure.Auth;

public static class AuthPolicies
{
    /// <summary>Signed in, with a staff role, and no pending password change. Also the fallback policy (house rule 1).</summary>
    public const string Staff = "Staff";

    /// <summary>Super admin only (Users &amp; roles).</summary>
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>Signed in, nothing more. Used by logout, me and change-password, which must work before the password is changed.</summary>
    public const string SignedIn = "SignedIn";

    /// <summary>May read model health answers (MOD-05). MVP: every staff role.</summary>
    public const string CanSeeHealthData = "CanSeeHealthData";

    public static void Configure(AuthorizationOptions options)
    {
        var staff = StaffPolicy();
        options.AddPolicy(Staff, staff);
        options.FallbackPolicy = staff;

        options.AddPolicy(SuperAdmin, p => p
            .RequireAuthenticatedUser()
            .RequireRole(Roles.SuperAdmin)
            .AddRequirements(new PasswordChangedRequirement()));

        options.AddPolicy(SignedIn, p => p.RequireAuthenticatedUser());

        options.AddPolicy(CanSeeHealthData, p => p
            .RequireAuthenticatedUser()
            .RequireRole(Roles.StaffRoles)
            .AddRequirements(new PasswordChangedRequirement()));
    }

    private static AuthorizationPolicy StaffPolicy() => new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireRole(Roles.StaffRoles)
        .AddRequirements(new PasswordChangedRequirement())
        .Build();
}
