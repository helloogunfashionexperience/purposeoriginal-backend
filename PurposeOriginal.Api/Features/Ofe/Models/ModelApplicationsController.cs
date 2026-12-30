using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Models.Dtos;
using PurposeOriginal.Api.Infrastructure.Abuse;

namespace PurposeOriginal.Api.Features.Ofe.Models;

/// <summary>Public: the model application form.</summary>
[ApiController]
[Route("api/ofe/{slug}/model-applications")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class ModelApplicationsController(ModelApplicationService applications, IHumanCheck humanCheck) : ControllerBase
{
    /// <summary>
    /// All 7 steps plus the 4 file ids from the upload endpoint. 201 on success, and also when exactly the same files are
    /// sent again (a lost reply: the original application is returned). 409 if this email already applied with other
    /// files. 400 leaves the uploads in place, so fix the answer and resubmit with the same file ids.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.PublicForm)]
    [ProducesResponseType<ModelApplicationSubmittedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ModelApplicationSubmittedResponse>> Submit(string slug, SubmitModelApplicationRequest request, CancellationToken ct)
    {
        if (!await humanCheck.VerifyAsync(request.TurnstileToken, this.RemoteIp(), ct))
            return this.ToProblem(PublicForm.HumanCheckFailed());

        var result = await applications.SubmitAsync(slug, request, ct);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : this.ToProblem(result.Error!);
    }
}
