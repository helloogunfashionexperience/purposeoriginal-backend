using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Infrastructure.Reference;

namespace PurposeOriginal.Api.Features.Locations;

/// <summary>Public: reference lists for the form dropdowns.</summary>
[ApiController]
[Route("api/locations")]
[AllowAnonymous]
[Produces("application/json")]
public sealed class LocationsController : ControllerBase
{
    /// <summary>States for the State dropdown. P1: NG only (36 states + Federal Capital Territory).</summary>
    [HttpGet("states")]
    [ResponseCache(Duration = 86400)]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyList<string>> GetStates([FromQuery] string country = "NG")
    {
        var states = States.For(country);
        return states is null
            ? Problem(title: $"No states are listed for country \"{country}\".", statusCode: StatusCodes.Status404NotFound)
            : Ok(states);
    }
}
