using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>Admin: ticket orders (list, filters, CSV, detail with payment attempts, resend email, clear review).</summary>
[Route("api/admin/ofe/ticket-orders")]
public sealed class AdminTicketOrdersController(AdminTicketOrderService orders) : AdminControllerBase
{
    /// <summary>Newest first. <c>needsReview=true</c> shows orders staff should look at (late or double payments).</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<TicketOrderListItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<TicketOrderListItemResponse>>> List([FromQuery] TicketOrderListQuery query, CancellationToken ct)
    {
        var result = await orders.ListAsync(query, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>The same filters as the list, every matching row, as CSV. Each export is logged.</summary>
    [HttpGet("export.csv")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Export([FromQuery] TicketOrderFilter filter, CancellationToken ct)
    {
        var result = await orders.ExportCsvAsync(filter, ct);
        return result.IsSuccess
            ? File(result.Value!.Content, "text/csv; charset=utf-8", result.Value.FileName)
            : this.ToProblem(result.Error!);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AdminTicketOrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminTicketOrderResponse>> Get(Guid id, CancellationToken ct)
    {
        var result = await orders.GetAsync(id, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Sends the ticket email again to the order's own address. Paid orders only. Logged.</summary>
    [HttpPost("{id:guid}/resend-email")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ResendEmail(Guid id, CancellationToken ct)
    {
        var result = await orders.ResendEmailAsync(id, ct);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error!);
    }

    /// <summary>
    /// Records a refund made in the Paystack dashboard: tickets become Void and the places go back on sale. Logged.
    /// 409 <c>already_refunded</c>, <c>ticket_checked_in</c>, or not a paid order.
    /// </summary>
    [HttpPost("{id:guid}/refund")]
    public async Task<ActionResult<AdminTicketOrderResponse>> Refund(Guid id, RefundTicketOrderRequest request, CancellationToken ct)
    {
        var result = await orders.RefundAsync(id, request, CurrentUserId, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Clears the "needs review" flag once dealt with. Logged with the reason that was cleared.</summary>
    [HttpPost("{id:guid}/resolve-review")]
    [ProducesResponseType<AdminTicketOrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminTicketOrderResponse>> ResolveReview(Guid id, CancellationToken ct)
    {
        var result = await orders.ResolveReviewAsync(id, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }
}
