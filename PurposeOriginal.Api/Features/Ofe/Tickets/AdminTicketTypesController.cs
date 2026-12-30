using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>Admin: an edition's ticket types. Sales dates are the edition's registration dates (Editions screen).</summary>
[Route("api/admin/ofe/ticket-types")]
public sealed class AdminTicketTypesController(TicketTypeService types) : AdminControllerBase
{
    /// <summary>Cheapest first, with places taken (<c>allocated</c>: paid + held) and <c>sold</c> (paid).</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AdminTicketTypeResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<AdminTicketTypeResponse>>> List([FromQuery, BindRequired] Guid editionId, CancellationToken ct)
    {
        var result = await types.ListAsync(editionId, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    [HttpPost]
    [ProducesResponseType<AdminTicketTypeResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdminTicketTypeResponse>> Create(CreateTicketTypeRequest request, CancellationToken ct)
    {
        var result = await types.CreateAsync(request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>A new price applies to new orders only. Each change is logged.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<AdminTicketTypeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdminTicketTypeResponse>> Update(Guid id, UpdateTicketTypeRequest request, CancellationToken ct)
    {
        var result = await types.UpdateAsync(id, request, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Only a type nobody has ordered (409 otherwise: switch it off instead).</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await types.DeleteAsync(id, ct);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error!);
    }
}
