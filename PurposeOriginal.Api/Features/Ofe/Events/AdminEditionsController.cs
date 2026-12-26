using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Events.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Events;

/// <summary>Admin: OFE editions, their form dates, and publishing.</summary>
[Route("api/admin/ofe/editions")]
public sealed class AdminEditionsController(EventService events) : AdminControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<EditionListItemResponse>> List(CancellationToken ct) => events.ListAsync(ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<EditionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EditionResponse>> Get(Guid id, CancellationToken ct) =>
        Respond(await events.GetAsync(id, ct));

    [HttpPost]
    [ProducesResponseType<EditionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<EditionResponse>> Create(CreateEditionRequest request, CancellationToken ct)
    {
        var result = await events.CreateAsync(request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value)
            : this.ToProblem(result.Error!);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<EditionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<EditionResponse>> Update(Guid id, UpdateEditionRequest request, CancellationToken ct) =>
        Respond(await events.UpdateAsync(id, request, ct));

    /// <summary>Sets all six form dates at once (send the current values for the forms you are not changing).</summary>
    [HttpPut("{id:guid}/form-dates")]
    [ProducesResponseType<EditionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EditionResponse>> UpdateFormDates(Guid id, UpdateFormDatesRequest request, CancellationToken ct) =>
        Respond(await events.UpdateFormDatesAsync(id, request, ct));

    [HttpPost("{id:guid}/publish")]
    [ProducesResponseType<EditionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EditionResponse>> Publish(Guid id, CancellationToken ct) =>
        Respond(await events.SetPublishedAsync(id, publish: true, ct));

    [HttpPost("{id:guid}/unpublish")]
    [ProducesResponseType<EditionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EditionResponse>> Unpublish(Guid id, CancellationToken ct) =>
        Respond(await events.SetPublishedAsync(id, publish: false, ct));

    private ActionResult<EditionResponse> Respond(ServiceResult<EditionResponse> result) =>
        result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
}
