using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Subscribers.Dtos;

namespace PurposeOriginal.Api.Features.Subscribers;

/// <summary>Admin: who is on the OFE mailing list, by edition and by how they took part. Subscribed people only.</summary>
[Route("api/admin/mailing-list")]
public sealed class AdminMailingListController(AdminMailingListService mailingList) : AdminControllerBase
{
    /// <summary>Most recent opt-in first. <c>totalCount</c> is the audience size.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<MailingListItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<MailingListItemResponse>>> List([FromQuery] MailingListQuery query, CancellationToken ct)
    {
        var result = await mailingList.ListAsync(query, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>The same audience as CSV (email addresses for a mailing tool). Each export is logged.</summary>
    [HttpGet("export.csv")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Export([FromQuery] MailingListFilter filter, CancellationToken ct)
    {
        var result = await mailingList.ExportCsvAsync(filter, ct);
        return result.IsSuccess
            ? File(result.Value!.Content, "text/csv; charset=utf-8", result.Value.FileName)
            : this.ToProblem(result.Error!);
    }
}
