using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Models.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Models;

/// <summary>
/// Admin: an edition's model call settings. Each edition has one, created with it. Its open and close dates are the
/// edition's casting dates (PUT /api/admin/ofe/editions/{id}/form-dates).
/// </summary>
[Route("api/admin/ofe/castings")]
public sealed class AdminCastingsController(CastingService castings) : AdminControllerBase
{
    [HttpGet]
    [ProducesResponseType<CastingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CastingResponse>> Get([FromQuery, BindRequired] Guid editionId, CancellationToken ct) =>
        Respond(await castings.GetForEditionAsync(editionId, ct));

    /// <summary>Title, age range (empty = no limit) and the WhatsApp link emailed to selected models.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<CastingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CastingResponse>> Update(Guid id, UpdateCastingRequest request, CancellationToken ct) =>
        Respond(await castings.UpdateAsync(id, request, ct));

    private ActionResult<CastingResponse> Respond(ServiceResult<CastingResponse> result) =>
        result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
}
