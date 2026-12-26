using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Volunteers.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Volunteers;

/// <summary>
/// Admin: an edition's volunteer teams. A new edition starts with Media, Protocol, Ushering, Backstage support and
/// Other, switched off: add each team's WhatsApp link, then switch it on.
/// </summary>
[Route("api/admin/ofe/departments")]
public sealed class AdminDepartmentsController(DepartmentService departments) : AdminControllerBase
{
    /// <summary>Named teams alphabetically, Other last, each with its volunteer count.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DepartmentResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<DepartmentResponse>>> List([FromQuery, BindRequired] Guid editionId, CancellationToken ct)
    {
        var result = await departments.ListAsync(editionId, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<DepartmentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DepartmentResponse>> Get(Guid id, CancellationToken ct) =>
        Respond(await departments.GetAsync(id, ct));

    [HttpPost]
    [ProducesResponseType<DepartmentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DepartmentResponse>> Create(CreateDepartmentRequest request, CancellationToken ct)
    {
        var result = await departments.CreateAsync(request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value)
            : this.ToProblem(result.Error!);
    }

    /// <summary>Name, WhatsApp link, on/off. A team can't be switched on without a link.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<DepartmentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DepartmentResponse>> Update(Guid id, UpdateDepartmentRequest request, CancellationToken ct) =>
        Respond(await departments.UpdateAsync(id, request, ct));

    /// <summary>Only a team nobody has joined; otherwise 409 (switch it off instead).</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await departments.DeleteAsync(id, ct);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error!);
    }

    private ActionResult<DepartmentResponse> Respond(ServiceResult<DepartmentResponse> result) =>
        result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
}
