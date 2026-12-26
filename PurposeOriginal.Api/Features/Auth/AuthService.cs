using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using PurposeOriginal.Api.Domain.Users;
using PurposeOriginal.Api.Features.Auth.Dtos;
using PurposeOriginal.Api.Features.Common;

namespace PurposeOriginal.Api.Features.Auth;

public sealed class AuthService(
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    TimeProvider time,
    ILogger<AuthService> logger)
{
    /// <summary>The same message for every failure, so the response never reveals whether an email has an account.</summary>
    public const string InvalidCredentials = "Email or password is incorrect.";

    public async Task<ServiceResult<CurrentUserResponse>> LoginAsync(LoginRequest request)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive)
            return ServiceError.Unauthorized(InvalidCredentials);

        // Counts failures; 5 in a row locks the account for 15 minutes (configured in Program.cs).
        var check = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!check.Succeeded)
        {
            if (check.IsLockedOut)
                logger.LogWarning("Sign-in refused for locked-out user {UserId}.", user.Id);
            return ServiceError.Unauthorized(InvalidCredentials);
        }

        user.LastLoginAt = time.GetUtcNow().UtcDateTime;
        await userManager.UpdateAsync(user);
        await signInManager.SignInAsync(user, isPersistent: false);

        return await ToResponseAsync(user);
    }

    public Task LogoutAsync() => signInManager.SignOutAsync();

    public async Task<ServiceResult<CurrentUserResponse>> GetCurrentAsync(ClaimsPrincipal principal)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null || !user.IsActive)
            return ServiceError.Unauthorized("Not signed in.");
        return await ToResponseAsync(user);
    }

    public async Task<ServiceResult<Success>> ChangePasswordAsync(ClaimsPrincipal principal, ChangePasswordRequest request)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null || !user.IsActive)
            return ServiceError.Unauthorized("Not signed in.");

        if (request.NewPassword == request.CurrentPassword)
            return ServiceError.Validation("newPassword", "Choose a password different from your current one.");

        // Also rotates the security stamp, which ends the user's other sessions.
        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            var errors = result.Errors
                .GroupBy(e => e.Code == "PasswordMismatch" ? "currentPassword" : "newPassword")
                .ToDictionary(g => g.Key, g => g.Select(e => e.Code == "PasswordMismatch"
                    ? "Current password is incorrect." : e.Description).ToArray());
            return ServiceError.Validation(errors);
        }

        user.MustChangePassword = false;
        await userManager.UpdateAsync(user);
        await signInManager.RefreshSignInAsync(user);   // new cookie without the "must change password" claim
        return Success.Value;
    }

    private async Task<CurrentUserResponse> ToResponseAsync(User user) => new(
        user.Id,
        user.Email ?? "",
        user.FirstName,
        user.LastName,
        (await userManager.GetRolesAsync(user)).Order().ToList(),
        user.MustChangePassword);
}
