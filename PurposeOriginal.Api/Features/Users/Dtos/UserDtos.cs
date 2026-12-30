using System.ComponentModel.DataAnnotations;

namespace PurposeOriginal.Api.Features.Users.Dtos;

/// <summary>
/// A staff account. <c>Role</c> is SuperAdmin or Admin. <c>MustChangePassword</c>: still on a temporary password.
/// <c>IsLockedOut</c>: 5 wrong passwords in a row; a password reset clears it.
/// </summary>
public sealed record UserResponse(
    Guid Id, string Email, string FirstName, string LastName, string? Role, bool IsActive, bool MustChangePassword,
    bool IsLockedOut, DateTime? LastLoginAt, DateTime CreatedAt);

/// <summary>Give the new person the temporary password yourself (e.g. by phone); they must change it on first sign-in.</summary>
public sealed record CreateUserRequest
{
    [Required, StringLength(100)] public required string FirstName { get; init; }
    [Required, StringLength(100)] public required string LastName { get; init; }
    [Required, EmailAddress, StringLength(254)] public required string Email { get; init; }
    /// <summary>SuperAdmin or Admin.</summary>
    [Required] public required string Role { get; init; }
    [Required, StringLength(128, MinimumLength = 12)] public required string TemporaryPassword { get; init; }
}

/// <summary>A role change signs the person out within a minute, so their next sign-in has the new role.</summary>
public sealed record UpdateUserRequest
{
    [Required, StringLength(100)] public required string FirstName { get; init; }
    [Required, StringLength(100)] public required string LastName { get; init; }
    [Required] public required string Role { get; init; }
}

public sealed record ResetPasswordRequest
{
    [Required, StringLength(128, MinimumLength = 12)] public required string TemporaryPassword { get; init; }
}
