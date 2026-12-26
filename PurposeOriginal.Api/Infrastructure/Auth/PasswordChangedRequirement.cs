using Microsoft.AspNetCore.Authorization;

namespace PurposeOriginal.Api.Infrastructure.Auth;

/// <summary>Fails while the user still has a temporary password (MustChangePassword).</summary>
public sealed class PasswordChangedRequirement : IAuthorizationRequirement;

public sealed class PasswordChangedHandler : AuthorizationHandler<PasswordChangedRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PasswordChangedRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true && !context.User.HasClaim(AppClaims.MustChangePassword, "true"))
            context.Succeed(requirement);
        else
            context.Fail(new AuthorizationFailureReason(this, AppClaims.PasswordChangeRequiredCode));
        return Task.CompletedTask;
    }
}
