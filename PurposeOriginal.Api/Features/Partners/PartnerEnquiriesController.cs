using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Partners.Dtos;
using PurposeOriginal.Api.Infrastructure.Abuse;

namespace PurposeOriginal.Api.Features.Partners;

/// <summary>Public: the "Become a partner" form.</summary>
[ApiController]
[Route("api/partner-enquiries")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.PublicForm)]
[Produces("application/json")]
public sealed class PartnerEnquiriesController(PartnerEnquiryService enquiries, IHumanCheck humanCheck) : ControllerBase
{
    /// <summary>Saves the enquiry for the partnerships team. No email is sent; show a thank-you message on 204.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Submit(SubmitPartnerEnquiryRequest request, CancellationToken ct)
    {
        if (!await humanCheck.VerifyAsync(request.TurnstileToken, this.RemoteIp(), ct))
            return this.ToProblem(PublicForm.HumanCheckFailed());

        var result = await enquiries.SubmitAsync(request, ct);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error!);
    }
}
