using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>Admin, event day: check-in (phone-first screen) and the printable guest list.</summary>
[Route("api/admin/ofe")]
public sealed class AdminCheckInController(CheckInService checkIn) : AdminControllerBase
{
    /// <summary>
    /// Admits a ticket once. 200 checked in; 409 <c>already_checked_in</c> (with when and by whom) or <c>ticket_void</c>;
    /// 404 if it isn't a paid ticket for this edition.
    /// </summary>
    [HttpPost("check-in")]
    [ProducesResponseType<CheckInResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CheckInResponse>> CheckIn(CheckInRequest request, CancellationToken ct)
    {
        var result = await checkIn.CheckInAsync(request, CurrentUserId, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>When a QR won't scan: search by name, email, WhatsApp number or booking reference. Up to 20 tickets.</summary>
    [HttpGet("check-in/search")]
    [ProducesResponseType<IReadOnlyList<CheckInSearchItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<CheckInSearchItemResponse>>> Search(
        [FromQuery, BindRequired] Guid editionId, [FromQuery] string? q, CancellationToken ct)
    {
        var result = await checkIn.SearchAsync(editionId, q, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Every ticket that can get in, A–Z, as CSV to print before the event (for when the venue's internet fails). Logged.</summary>
    [HttpGet("guest-list.csv")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GuestList([FromQuery, BindRequired] Guid editionId, CancellationToken ct)
    {
        var result = await checkIn.GuestListCsvAsync(editionId, ct);
        return result.IsSuccess
            ? File(result.Value!.Content, "text/csv; charset=utf-8", result.Value.FileName)
            : this.ToProblem(result.Error!);
    }
}
