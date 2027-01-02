using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Content.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Content;

/// <summary>
/// Admin: what an edition's page shows: text and cover, programme, people (speakers, designers, performers, mentors)
/// and sponsors. Images are uploaded one per request (multipart, field <c>file</c>; JPG, PNG or HEIC up to 10 MB).
/// </summary>
[Route("api/admin/ofe")]
public sealed class AdminEditionContentController(EditionContentService content) : AdminControllerBase
{
    // ---------- Text and cover ----------

    [HttpGet("editions/{editionId:guid}/content")]
    [ProducesResponseType<EditionContentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EditionContentResponse>> GetContent(Guid editionId, CancellationToken ct) =>
        Respond(await content.GetAsync(editionId, ct));

    /// <summary>Theme, description, highlights and video link. Send every field; null or "" clears one.</summary>
    [HttpPut("editions/{editionId:guid}/content")]
    [ProducesResponseType<EditionContentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EditionContentResponse>> UpdateContent(Guid editionId, UpdateEditionContentRequest request, CancellationToken ct) =>
        Respond(await content.UpdateAsync(editionId, request, ct));

    /// <summary>Sets or replaces the cover image (shrunk to 2400 px on the longest side).</summary>
    [HttpPut("editions/{editionId:guid}/cover")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PublicImageService.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = PublicImageService.MaxRequestBytes)]
    [ProducesResponseType<EditionContentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<EditionContentResponse>> SetCover(Guid editionId, [FromForm] ImageUploadRequest request, CancellationToken ct) =>
        Respond(await content.SetCoverAsync(editionId, request.File, ct));

    [HttpDelete("editions/{editionId:guid}/cover")]
    [ProducesResponseType<EditionContentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EditionContentResponse>> RemoveCover(Guid editionId, CancellationToken ct) =>
        Respond(await content.RemoveCoverAsync(editionId, ct));

    // ---------- Programme ----------

    /// <summary>By start time.</summary>
    [HttpGet("editions/{editionId:guid}/programme")]
    [ProducesResponseType<IReadOnlyList<ProgrammeItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ProgrammeItemResponse>>> ListProgramme(Guid editionId, CancellationToken ct) =>
        Respond(await content.ListProgrammeAsync(editionId, ct));

    [HttpPost("editions/{editionId:guid}/programme")]
    [ProducesResponseType<ProgrammeItemResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProgrammeItemResponse>> AddProgrammeItem(Guid editionId, SaveProgrammeItemRequest request, CancellationToken ct) =>
        Created(await content.AddProgrammeItemAsync(editionId, request, ct));

    [HttpPut("programme/{id:guid}")]
    [ProducesResponseType<ProgrammeItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProgrammeItemResponse>> UpdateProgrammeItem(Guid id, SaveProgrammeItemRequest request, CancellationToken ct) =>
        Respond(await content.UpdateProgrammeItemAsync(id, request, ct));

    [HttpDelete("programme/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteProgrammeItem(Guid id, CancellationToken ct) =>
        await content.DeleteProgrammeItemAsync(id, ct) ? NoContent() : this.ToProblem(ServiceError.NotFound("Programme item"));

    // ---------- People ----------

    /// <summary>In the order shown on the page (SortOrder, then name).</summary>
    [HttpGet("editions/{editionId:guid}/people")]
    [ProducesResponseType<IReadOnlyList<AdminPersonResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<AdminPersonResponse>>> ListPeople(Guid editionId, CancellationToken ct) =>
        Respond(await content.ListPeopleAsync(editionId, ct));

    [HttpPost("editions/{editionId:guid}/people")]
    [ProducesResponseType<AdminPersonResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminPersonResponse>> AddPerson(Guid editionId, SavePersonRequest request, CancellationToken ct) =>
        Created(await content.AddPersonAsync(editionId, request, ct));

    /// <summary>Leave <c>sortOrder</c> out to keep the current position.</summary>
    [HttpPut("people/{id:guid}")]
    [ProducesResponseType<AdminPersonResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminPersonResponse>> UpdatePerson(Guid id, SavePersonRequest request, CancellationToken ct) =>
        Respond(await content.UpdatePersonAsync(id, request, ct));

    [HttpDelete("people/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePerson(Guid id, CancellationToken ct) =>
        await content.DeletePersonAsync(id, ct) ? NoContent() : this.ToProblem(ServiceError.NotFound("Person"));

    /// <summary>Sets or replaces the person's photo (shrunk to 1200 px on the longest side).</summary>
    [HttpPut("people/{id:guid}/photo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PublicImageService.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = PublicImageService.MaxRequestBytes)]
    [ProducesResponseType<AdminPersonResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<AdminPersonResponse>> SetPersonPhoto(Guid id, [FromForm] ImageUploadRequest request, CancellationToken ct) =>
        Respond(await content.SetPersonPhotoAsync(id, request.File, ct));

    [HttpDelete("people/{id:guid}/photo")]
    [ProducesResponseType<AdminPersonResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminPersonResponse>> RemovePersonPhoto(Guid id, CancellationToken ct) =>
        Respond(await content.RemovePersonPhotoAsync(id, ct));

    // ---------- Sponsors ----------

    /// <summary>In the order shown on the page (SortOrder, then name).</summary>
    [HttpGet("editions/{editionId:guid}/sponsors")]
    [ProducesResponseType<IReadOnlyList<AdminSponsorResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<AdminSponsorResponse>>> ListSponsors(Guid editionId, CancellationToken ct) =>
        Respond(await content.ListSponsorsAsync(editionId, ct));

    [HttpPost("editions/{editionId:guid}/sponsors")]
    [ProducesResponseType<AdminSponsorResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminSponsorResponse>> AddSponsor(Guid editionId, SaveSponsorRequest request, CancellationToken ct) =>
        Created(await content.AddSponsorAsync(editionId, request, ct));

    /// <summary>Leave <c>sortOrder</c> out to keep the current position.</summary>
    [HttpPut("sponsors/{id:guid}")]
    [ProducesResponseType<AdminSponsorResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminSponsorResponse>> UpdateSponsor(Guid id, SaveSponsorRequest request, CancellationToken ct) =>
        Respond(await content.UpdateSponsorAsync(id, request, ct));

    [HttpDelete("sponsors/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteSponsor(Guid id, CancellationToken ct) =>
        await content.DeleteSponsorAsync(id, ct) ? NoContent() : this.ToProblem(ServiceError.NotFound("Sponsor"));

    /// <summary>Sets or replaces the logo (shrunk to 800 px; PNG keeps a transparent background).</summary>
    [HttpPut("sponsors/{id:guid}/logo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PublicImageService.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = PublicImageService.MaxRequestBytes)]
    [ProducesResponseType<AdminSponsorResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<AdminSponsorResponse>> SetSponsorLogo(Guid id, [FromForm] ImageUploadRequest request, CancellationToken ct) =>
        Respond(await content.SetSponsorLogoAsync(id, request.File, ct));

    [HttpDelete("sponsors/{id:guid}/logo")]
    [ProducesResponseType<AdminSponsorResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminSponsorResponse>> RemoveSponsorLogo(Guid id, CancellationToken ct) =>
        Respond(await content.RemoveSponsorLogoAsync(id, ct));

    // ---------- Helpers ----------

    private ActionResult<T> Respond<T>(ServiceResult<T> result) =>
        result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);

    private ActionResult<T> Created<T>(ServiceResult<T> result) =>
        result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result.Error!);
}
