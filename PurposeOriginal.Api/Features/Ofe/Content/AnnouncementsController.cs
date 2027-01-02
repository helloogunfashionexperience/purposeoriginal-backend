using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Content.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Content;

/// <summary>Public: OFE updates (OFE-05), newest first.</summary>
[ApiController]
[Route("api/ofe/announcements")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class AnnouncementsController(AnnouncementService announcements) : ControllerBase
{
    /// <summary>All published updates, or only one edition's with <c>?edition=ofe-2027</c> (404 if that edition isn't published).</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<AnnouncementListItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<AnnouncementListItemResponse>>> List([FromQuery] PublicAnnouncementQuery query, CancellationToken ct)
    {
        var result = await announcements.ListPublicAsync(query, ct);
        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AnnouncementResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnnouncementResponse>> Get(Guid id, CancellationToken ct)
    {
        var a = await announcements.GetPublicAsync(id, ct);
        return a is null ? this.ToProblem(ServiceError.NotFound("Update")) : Ok(a);
    }
}
