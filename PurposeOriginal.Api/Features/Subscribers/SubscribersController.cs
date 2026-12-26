using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Subscribers.Dtos;
using PurposeOriginal.Api.Infrastructure.Abuse;

namespace PurposeOriginal.Api.Features.Subscribers;

/// <summary>Public: join and leave the OFE mailing list.</summary>
[ApiController]
[Route("api/subscribers")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.PublicForm)]
[Produces("application/json")]
public sealed class SubscribersController(SubscriberService subscribers, IHumanCheck humanCheck) : ControllerBase
{
    /// <summary>"Get OFE updates". 204 whether or not the email was already on the list.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Subscribe(SubscribeRequest request, CancellationToken ct)
    {
        if (!await humanCheck.VerifyAsync(request.TurnstileToken, this.RemoteIp(), ct))
            return this.ToProblem(PublicForm.HumanCheckFailed());

        var result = await subscribers.SubscribeAsync(request, ct);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error!);
    }

    /// <summary>Called by the "Unsubscribe from OFE updates" confirm page with the token from the email link.</summary>
    [HttpPost("unsubscribe/{token}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unsubscribe(string token, CancellationToken ct) =>
        await subscribers.UnsubscribeAsync(token, ct)
            ? NoContent()
            : Problem(title: "This unsubscribe link isn't valid.", statusCode: StatusCodes.Status404NotFound);
}
