using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Emails.Dtos;

namespace PurposeOriginal.Api.Features.Emails;

/// <summary>Admin: emails the API couldn't send, and sending them again.</summary>
[Route("api/admin/emails")]
public sealed class AdminEmailsController(AdminEmailService emails) : AdminControllerBase
{
    /// <summary>
    /// Newest first. <c>status</c> defaults to Failed (6 failed tries). Pending shows what is waiting, which is
    /// everything while no email provider is connected. Sent emails are kept 30 days.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<OutboundEmailResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResponse<OutboundEmailResponse>>> List([FromQuery] OutboundEmailListQuery query, CancellationToken ct) =>
        Ok(await emails.ListAsync(query, ct));

    /// <summary>Sends a Failed email again (within a minute, with a fresh set of tries). Logged.</summary>
    [HttpPost("{id:guid}/retry")]
    [ProducesResponseType<OutboundEmailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OutboundEmailResponse>> Retry(Guid id, CancellationToken ct)
    {
        var result = await emails.RetryAsync(id, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Sends every Failed email again, e.g. after the provider was down. Logged.</summary>
    [HttpPost("retry-failed")]
    [ProducesResponseType<RetryFailedEmailsResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<RetryFailedEmailsResponse>> RetryAllFailed(CancellationToken ct) =>
        Ok(await emails.RetryAllFailedAsync(ct));
}
