using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Users.Dtos;
using PurposeOriginal.Api.Infrastructure.Auth;

namespace PurposeOriginal.Api.Features.Users;

/// <summary>
/// Users &amp; roles: staff accounts. Super admin only. Accounts are never deleted, only deactivated, so "checked in by"
/// and "refunded by" keep their names.
/// </summary>
[Route("api/admin/users")]
[Authorize(Policy = AuthPolicies.SuperAdmin)]
public sealed class AdminUsersController(UserService users) : AdminControllerBase
{
    /// <summary>Everyone with an account: active first, then A–Z, with last sign-in.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UserResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<UserResponse>>> List(CancellationToken ct) => Ok(await users.ListAsync(ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserResponse>> Get(Guid id, CancellationToken ct)
    {
        var result = await users.GetAsync(id, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Adds a staff account with a temporary password (12+ characters) they must change on first sign-in. 409 if the email has an account.</summary>
    [HttpPost]
    [ProducesResponseType<UserResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserResponse>> Create(CreateUserRequest request, CancellationToken ct)
    {
        var result = await users.CreateAsync(request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Name and role. A role change signs them out within a minute. 409 <c>last_super_admin</c>.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserResponse>> Update(Guid id, UpdateUserRequest request, CancellationToken ct)
    {
        var result = await users.UpdateAsync(id, request, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Stops them signing in and ends their sessions within a minute. 409 <c>own_account</c> or <c>last_super_admin</c>.</summary>
    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserResponse>> Deactivate(Guid id, CancellationToken ct)
    {
        var result = await users.DeactivateAsync(id, CurrentUserId, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    [HttpPost("{id:guid}/reactivate")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserResponse>> Reactivate(Guid id, CancellationToken ct)
    {
        var result = await users.ReactivateAsync(id, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>
    /// A new temporary password (give it to them yourself); they must change it on sign-in. Clears a lockout and ends
    /// their sessions. 409 <c>own_account</c>: use Change password instead.
    /// </summary>
    [HttpPost("{id:guid}/reset-password")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserResponse>> ResetPassword(Guid id, ResetPasswordRequest request, CancellationToken ct)
    {
        var result = await users.ResetPasswordAsync(id, request, CurrentUserId, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }
}
