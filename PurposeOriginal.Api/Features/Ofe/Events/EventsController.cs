using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Ofe.Events.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Events;

/// <summary>Public: published OFE editions and the state of each form.</summary>
[ApiController]
[Route("api/ofe")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class EventsController(EventService events) : ControllerBase
{
    /// <summary>The next Published edition that hasn't ended; otherwise the most recent past one.</summary>
    [HttpGet("current")]
    [ProducesResponseType<EventResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EventResponse>> Current(CancellationToken ct)
    {
        var e = await events.GetCurrentAsync(ct);
        return e is null ? Problem(title: "No published edition yet.", statusCode: 404) : Ok(e);
    }

    /// <summary>The archive (OFE-04): Published editions that have ended, newest first.</summary>
    [HttpGet("editions")]
    public Task<IReadOnlyList<ArchivedEditionResponse>> Past(CancellationToken ct) => events.ListPastAsync(ct);

    [HttpGet("{slug}")]
    [ProducesResponseType<EventResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EventResponse>> BySlug(string slug, CancellationToken ct)
    {
        var e = await events.GetPublishedBySlugAsync(slug, ct);
        return e is null ? Problem(title: "Edition not found.", statusCode: 404) : Ok(e);
    }
}
