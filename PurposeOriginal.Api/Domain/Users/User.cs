using Microsoft.AspNetCore.Identity;

namespace PurposeOriginal.Api.Domain.Users;

/// <summary>
/// A Purpose Original account. One table for everyone: in Phase 1 only staff have accounts;
/// Phase 2 adds public sign-up to the same table.
/// </summary>
public class User : IdentityUser<Guid>
{
    public User() => Id = Guid.CreateVersion7();   // can't inherit BaseEntity (already inherits IdentityUser)

    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public bool IsActive { get; set; } = true;            // false = deactivated: can't sign in, sessions end
    public bool MustChangePassword { get; set; } = true;  // first sign-in, or after a temporary password
    public DateTime? LastLoginAt { get; set; }
    public DateTime CreatedAt { get; set; }
}
