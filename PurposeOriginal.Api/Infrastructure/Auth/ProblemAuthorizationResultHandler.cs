using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

namespace PurposeOriginal.Api.Infrastructure.Auth;

/// <summary>
/// Turns authorization failures into ProblemDetails. A user who still has a temporary password gets
/// 403 with code "password_change_required", so the dashboard knows to show the Change password screen.
/// </summary>
public sealed class ProblemAuthorizationResultHandler(IProblemDetailsService problems) : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Forbidden && result.AuthorizationFailure?.FailureReasons
                .Any(r => r.Message == AppClaims.PasswordChangeRequiredCode) == true
            && context.User.HasClaim(AppClaims.MustChangePassword, "true"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await problems.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Password change required",
                    Detail = "Change your temporary password before using the dashboard.",
                    Extensions = { ["code"] = AppClaims.PasswordChangeRequiredCode },
                },
            });
            return;
        }

        await _default.HandleAsync(next, context, policy, result);
    }
}
