namespace PurposeOriginal.Api.Domain.Users;

/// <summary>MVP roles. More (check-in only, Moderator, ...) are added when the team needs them.</summary>
public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";   // everything, including Users & roles
    public const string Admin = "Admin";             // runs OFE; can't manage users

    /// <summary>For [Authorize(Roles = ...)]: any staff role.</summary>
    public const string Staff = SuperAdmin + "," + Admin;

    public static readonly string[] All = [SuperAdmin, Admin];
    public static readonly string[] StaffRoles = [SuperAdmin, Admin];
}
