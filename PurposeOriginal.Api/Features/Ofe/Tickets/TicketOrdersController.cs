using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;
using PurposeOriginal.Api.Infrastructure.Abuse;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>Public: booking a place (free or paid) and the confirmation page.</summary>
[ApiController]
[Route("api")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.PublicForm)]
[Produces("application/json")]
public sealed class TicketOrdersController(TicketOrderService orders, IHumanCheck humanCheck) : ControllerBase
{
    /// <summary>
    /// Free type: 201 with the reference (tickets issued, email queued). If this email already has a free place of this
    /// type: 200 with <c>alreadyBooked</c>, no reference, and the ticket email sent again.
    /// Paid type: 201 with <c>authorizationUrl</c>; send the buyer there before <c>reservedUntil</c>.
    /// 409 <c>sold_out</c>; 403 when registration isn't open; 503 if payment can't start (try again).
    /// </summary>
    [HttpPost("ofe/{slug}/ticket-orders")]
    [ProducesResponseType<TicketOrderCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<TicketOrderCreatedResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<TicketOrderCreatedResponse>> Create(string slug, CreateTicketOrderRequest request, CancellationToken ct)
    {
        if (!await humanCheck.VerifyAsync(request.TurnstileToken, this.RemoteIp(), ct))
            return this.ToProblem(PublicForm.HumanCheckFailed());

        var result = await orders.CreateAsync(slug, request, ct);
        if (!result.IsSuccess) return this.ToProblem(result.Error!);
        return result.Value!.AlreadyBooked ? Ok(result.Value) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    /// <summary>
    /// The confirmation page (Paystack returns buyers to it). A Reserved order is checked with Paystack first.
    /// Tickets and their QR tokens only once Paid. Poll every few seconds while Reserved.
    /// </summary>
    [HttpGet("ticket-orders/{reference}")]
    [ProducesResponseType<TicketOrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketOrderResponse>> Get(string reference, CancellationToken ct)
    {
        var result = await orders.GetAsync(reference, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>"Try again" while the hold lasts: a fresh Paystack checkout. 409 <c>already_paid</c> or <c>hold_ended</c>.</summary>
    [HttpPost("ticket-orders/{reference}/pay")]
    [ProducesResponseType<PaymentStartedResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<PaymentStartedResponse>> PayAgain(string reference, CancellationToken ct)
    {
        var result = await orders.PayAgainAsync(reference, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }
}
