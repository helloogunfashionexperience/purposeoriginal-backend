using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Content.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Content;

/// <summary>Admin: OFE updates (screens say "Updates"). Drafts, scheduled and published.</summary>
[Route("api/admin/ofe/announcements")]
public sealed class AdminAnnouncementsController(AnnouncementService announcements) : AdminControllerBase
{
    /// <summary>Drafts and scheduled first, then published (newest first). Filter by edition and state.</summary>
    [HttpGet]
    public Task<PagedResponse<AdminAnnouncementListItemResponse>> List([FromQuery] AdminAnnouncementQuery query, CancellationToken ct) =>
        announcements.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AdminAnnouncementResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminAnnouncementResponse>> Get(Guid id, CancellationToken ct) =>
        Respond(await announcements.GetAsync(id, ct));

    [HttpPost]
    [ProducesResponseType<AdminAnnouncementResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminAnnouncementResponse>> Create(SaveAnnouncementRequest request, CancellationToken ct)
    {
        var result = await announcements.CreateAsync(request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value)
            : this.ToProblem(result.Error!);
    }

    /// <summary>Send every field. To unpublish, send <c>publishedAt: null</c>.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<AdminAnnouncementResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminAnnouncementResponse>> Update(Guid id, SaveAnnouncementRequest request, CancellationToken ct) =>
        Respond(await announcements.UpdateAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await announcements.DeleteAsync(id, ct) ? NoContent() : this.ToProblem(ServiceError.NotFound("Update"));

    /// <summary>Sets or replaces the image (multipart, field <c>file</c>; shrunk to 2400 px on the longest side).</summary>
    [HttpPut("{id:guid}/image")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PublicImageService.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = PublicImageService.MaxRequestBytes)]
    [ProducesResponseType<AdminAnnouncementResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<AdminAnnouncementResponse>> SetImage(Guid id, [FromForm] ImageUploadRequest request, CancellationToken ct) =>
        Respond(await announcements.SetImageAsync(id, request.File, ct));

    [HttpDelete("{id:guid}/image")]
    [ProducesResponseType<AdminAnnouncementResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminAnnouncementResponse>> RemoveImage(Guid id, CancellationToken ct) =>
        Respond(await announcements.RemoveImageAsync(id, ct));

    private ActionResult<AdminAnnouncementResponse> Respond(ServiceResult<AdminAnnouncementResponse> result) =>
        result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
}
