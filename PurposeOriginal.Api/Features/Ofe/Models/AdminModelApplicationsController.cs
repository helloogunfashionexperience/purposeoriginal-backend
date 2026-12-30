using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Models.Dtos;
using PurposeOriginal.Api.Infrastructure.Auth;

namespace PurposeOriginal.Api.Features.Ofe.Models;

/// <summary>Admin: model applications (list, filters, CSV, detail with photos and video, status).</summary>
[Route("api/admin/ofe/model-applications")]
public sealed class AdminModelApplicationsController(ModelApplicationService applications, IAuthorizationService authorization)
    : AdminControllerBase
{
    /// <summary>Newest first. No health answers in the list.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<ModelApplicationListItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<ModelApplicationListItemResponse>>> List([FromQuery] ModelApplicationListQuery query, CancellationToken ct)
    {
        var result = await applications.ListAsync(query, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>The same filters as the list, every matching row, as CSV (no health answers). Each export is logged.</summary>
    [HttpGet("export.csv")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/csv")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Export([FromQuery] ModelApplicationFilter filter, CancellationToken ct)
    {
        var result = await applications.ExportCsvAsync(filter, ct);
        return result.IsSuccess
            ? File(result.Value!.Content, "text/csv; charset=utf-8", result.Value.FileName)
            : this.ToProblem(result.Error!);
    }

    /// <summary>
    /// The full application. Photo and video links are made fresh for each request and expire at
    /// <c>portfolio.linksExpireAt</c> (15 minutes): reload the page for new ones. <c>health</c> is null without access.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ModelApplicationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ModelApplicationResponse>> Get(Guid id, CancellationToken ct) =>
        Respond(await applications.GetAsync(id, await CanSeeHealthAsync(), ct));

    /// <summary>Records who made the change and when. Selected emails the model the selected-models WhatsApp link.</summary>
    [HttpPut("{id:guid}/status")]
    [ProducesResponseType<ModelApplicationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ModelApplicationResponse>> UpdateStatus(Guid id, UpdateModelApplicationStatusRequest request, CancellationToken ct) =>
        Respond(await applications.UpdateStatusAsync(id, request, CurrentUserId, await CanSeeHealthAsync(), ct));

    private async Task<bool> CanSeeHealthAsync() =>
        (await authorization.AuthorizeAsync(User, AuthPolicies.CanSeeHealthData)).Succeeded;

    private ActionResult<ModelApplicationResponse> Respond(ServiceResult<ModelApplicationResponse> result) =>
        result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
}
