using System.ComponentModel.DataAnnotations;

namespace PurposeOriginal.Api.Features.Auth.Dtos;

public sealed record LoginRequest
{
    [EmailAddress, StringLength(256)]
    public required string Email { get; init; }

    [StringLength(256, MinimumLength = 1)]
    public required string Password { get; init; }
}

public sealed record ChangePasswordRequest
{
    [StringLength(256, MinimumLength = 1)]
    public required string CurrentPassword { get; init; }

    [StringLength(256, MinimumLength = 12)]
    public required string NewPassword { get; init; }
}

/// <summary>Who is signed in. The dashboard calls GET /api/auth/me on load.</summary>
public sealed record CurrentUserResponse(
    Guid Id, string Email, string FirstName, string LastName, IReadOnlyList<string> Roles, bool MustChangePassword);
