using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Infrastructure.Auth;

namespace PurposeOriginal.Api.Features.Common;

/// <summary>
/// Base for every admin controller (house rule 2). Each subclass sets its own /api/admin/{section}/... route.
/// Staff only; narrower roles are added with [Authorize(Policy = ...)] on the subclass.
/// </summary>
[ApiController]
[Authorize(Policy = AuthPolicies.Staff)]
[Produces("application/json")]
public abstract class AdminControllerBase : ControllerBase
{
    protected Guid CurrentUserId => User.GetUserId()
        ?? throw new InvalidOperationException("Admin endpoint reached without a signed-in user.");
}
