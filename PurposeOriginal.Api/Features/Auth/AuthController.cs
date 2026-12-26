using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PurposeOriginal.Api.Features.Auth.Dtos;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Infrastructure.Abuse;
using PurposeOriginal.Api.Infrastructure.Auth;

namespace PurposeOriginal.Api.Features.Auth;

/// <summary>
/// One Purpose Original sign-in. There is no public register endpoint: in Phase 1 a Super admin creates staff accounts.
/// The session is an HttpOnly, Secure, SameSite=Strict cookie.
/// </summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CurrentUserResponse>> Login(LoginRequest request)
    {
        var result = await auth.LoginAsync(request);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    [HttpPost("logout")]
    [Authorize(Policy = AuthPolicies.SignedIn)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout()
    {
        await auth.LogoutAsync();
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize(Policy = AuthPolicies.SignedIn)]
    [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CurrentUserResponse>> Me()
    {
        var result = await auth.GetCurrentAsync(User);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Minimum 12 characters. While a temporary password is in use, every admin endpoint returns 403 until this succeeds.</summary>
    [HttpPost("change-password")]
    [Authorize(Policy = AuthPolicies.SignedIn)]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        var result = await auth.ChangePasswordAsync(User, request);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error!);
    }
}
