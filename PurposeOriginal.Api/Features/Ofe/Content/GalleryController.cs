using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Content.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Content;

/// <summary>Public: an edition's photo gallery.</summary>
[ApiController]
[Route("api/ofe")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class GalleryController(GalleryService gallery) : ControllerBase
{
    /// <summary>The edition's published albums that have photos, in the order staff set.</summary>
    [HttpGet("{slug}/gallery")]
    [ProducesResponseType<GalleryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GalleryResponse>> ForEdition(string slug, CancellationToken ct)
    {
        var result = await gallery.GetPublicGalleryAsync(slug, ct);
        return result is null ? this.ToProblem(ServiceError.NotFound("Edition")) : Ok(result);
    }

    /// <summary>One album's photos, in order. 404 if the album or its edition isn't published.</summary>
    [HttpGet("gallery/{albumId:guid}")]
    [ProducesResponseType<GalleryAlbumResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GalleryAlbumResponse>> Album(Guid albumId, CancellationToken ct)
    {
        var result = await gallery.GetPublicAlbumAsync(albumId, ct);
        return result is null ? this.ToProblem(ServiceError.NotFound("Album")) : Ok(result);
    }
}
