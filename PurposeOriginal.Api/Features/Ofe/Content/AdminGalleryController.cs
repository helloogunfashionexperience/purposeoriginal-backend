using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Content.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Content;

/// <summary>Admin: gallery albums per edition and their photos (uploaded one per request).</summary>
[Route("api/admin/ofe")]
public sealed class AdminGalleryController(GalleryService gallery) : AdminControllerBase
{
    /// <summary>All albums, published or not, in display order, with photo counts and covers.</summary>
    [HttpGet("editions/{editionId:guid}/gallery")]
    [ProducesResponseType<IReadOnlyList<AdminGalleryAlbumResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<AdminGalleryAlbumResponse>>> ListAlbums(Guid editionId, CancellationToken ct) =>
        Respond(await gallery.ListAlbumsAsync(editionId, ct));

    [HttpPost("editions/{editionId:guid}/gallery")]
    [ProducesResponseType<AdminGalleryAlbumDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminGalleryAlbumDetailResponse>> CreateAlbum(Guid editionId, SaveGalleryAlbumRequest request, CancellationToken ct)
    {
        var result = await gallery.CreateAlbumAsync(editionId, request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(GetAlbum), new { id = result.Value!.Id }, result.Value)
            : this.ToProblem(result.Error!);
    }

    [HttpGet("gallery/albums/{id:guid}")]
    [ProducesResponseType<AdminGalleryAlbumDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminGalleryAlbumDetailResponse>> GetAlbum(Guid id, CancellationToken ct) =>
        Respond(await gallery.GetAlbumAsync(id, ct));

    /// <summary>Title, category, published or hidden, position.</summary>
    [HttpPut("gallery/albums/{id:guid}")]
    [ProducesResponseType<AdminGalleryAlbumDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminGalleryAlbumDetailResponse>> UpdateAlbum(Guid id, SaveGalleryAlbumRequest request, CancellationToken ct) =>
        Respond(await gallery.UpdateAlbumAsync(id, request, ct));

    /// <summary>Deletes the album and all its photos. Ask for confirmation first.</summary>
    [HttpDelete("gallery/albums/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAlbum(Guid id, CancellationToken ct) =>
        await gallery.DeleteAlbumAsync(id, ct) ? NoContent() : this.ToProblem(ServiceError.NotFound("Album"));

    /// <summary>Adds one photo at the end of the album (shrunk to 2400 px on the longest side, location data removed).</summary>
    [HttpPost("gallery/albums/{id:guid}/photos")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PublicImageService.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = PublicImageService.MaxRequestBytes)]
    [ProducesResponseType<AdminGalleryPhotoResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<AdminGalleryPhotoResponse>> AddPhoto(Guid id, [FromForm] GalleryPhotoUploadRequest request, CancellationToken ct)
    {
        var result = await gallery.AddPhotoAsync(id, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result.Error!);
    }

    /// <summary>Caption, alt text and position (the lowest is the album cover).</summary>
    [HttpPut("gallery/photos/{id:guid}")]
    [ProducesResponseType<AdminGalleryPhotoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminGalleryPhotoResponse>> UpdatePhoto(Guid id, UpdateGalleryPhotoRequest request, CancellationToken ct) =>
        Respond(await gallery.UpdatePhotoAsync(id, request, ct));

    [HttpDelete("gallery/photos/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePhoto(Guid id, CancellationToken ct) =>
        await gallery.DeletePhotoAsync(id, ct) ? NoContent() : this.ToProblem(ServiceError.NotFound("Photo"));

    private ActionResult<T> Respond<T>(ServiceResult<T> result) =>
        result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
}
