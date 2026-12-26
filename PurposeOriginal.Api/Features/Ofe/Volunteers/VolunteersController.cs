using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Volunteers.Dtos;
using PurposeOriginal.Api.Infrastructure.Abuse;

namespace PurposeOriginal.Api.Features.Ofe.Volunteers;

/// <summary>Public: the volunteer form.</summary>
[ApiController]
[Route("api/ofe/{slug}/volunteers")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class VolunteersController(VolunteerService volunteers, IHumanCheck humanCheck) : ControllerBase
{
    /// <summary>
    /// Registers a volunteer and returns their team's WhatsApp group link (201). The same email again for this edition
    /// returns the team they first chose with <c>alreadyRegistered: true</c> (200).
    /// 403 with <c>code</c> "form_not_open" (plus <c>state</c>, <c>opensAt</c>) when volunteering isn't open,
    /// or "human_check_failed" when the Turnstile check fails.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.PublicForm)]
    [ProducesResponseType<VolunteerRegisteredResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<VolunteerRegisteredResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<VolunteerRegisteredResponse>> Register(string slug, RegisterVolunteerRequest request, CancellationToken ct)
    {
        if (!await humanCheck.VerifyAsync(request.TurnstileToken, this.RemoteIp(), ct))
            return this.ToProblem(PublicForm.HumanCheckFailed());

        var result = await volunteers.RegisterAsync(slug, request, ct);
        if (!result.IsSuccess) return this.ToProblem(result.Error!);
        return result.Value!.Created
            ? StatusCode(StatusCodes.Status201Created, result.Value.Response)
            : Ok(result.Value.Response);
    }
}
