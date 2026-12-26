using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Volunteers.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Volunteers;

/// <summary>Admin: an edition's volunteers (list, filters, search, CSV, status).</summary>
[Route("api/admin/ofe/volunteers")]
public sealed class AdminVolunteersController(VolunteerService volunteers) : AdminControllerBase
{
    /// <summary>Newest first. Search matches name, email, WhatsApp number (any format) or city.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<VolunteerListItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<VolunteerListItemResponse>>> List([FromQuery] VolunteerListQuery query, CancellationToken ct)
    {
        var result = await volunteers.ListAsync(query, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>The same filters as the list, every matching row, as a CSV file. Each export is logged.</summary>
    [HttpGet("export.csv")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Export([FromQuery] VolunteerFilter filter, CancellationToken ct)
    {
        var result = await volunteers.ExportCsvAsync(filter, ct);
        return result.IsSuccess
            ? File(result.Value!.Content, "text/csv; charset=utf-8", result.Value.FileName)
            : this.ToProblem(result.Error!);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<VolunteerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<VolunteerResponse>> Get(Guid id, CancellationToken ct) =>
        Respond(await volunteers.GetAsync(id, ct));

    [HttpPut("{id:guid}/status")]
    [ProducesResponseType<VolunteerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<VolunteerResponse>> UpdateStatus(Guid id, UpdateVolunteerStatusRequest request, CancellationToken ct) =>
        Respond(await volunteers.UpdateStatusAsync(id, request, ct));

    private ActionResult<VolunteerResponse> Respond(ServiceResult<VolunteerResponse> result) =>
        result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
}
