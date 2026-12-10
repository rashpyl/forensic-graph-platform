using ForensicGraph.Application.Locations;
using ForensicGraph.Domain.Locations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ForensicGraph.Api.Controllers;

/// <summary>
/// Read-only HTTP surface for <see cref="Location"/> nodes. Locations are maintained by
/// the server when events are created, moved or deleted (the 50 m rule), so clients
/// only read them — for example to list the other events at the same place.
/// </summary>
[ApiController]
[Route("api/locations")]
[Produces("application/json")]
public sealed class LocationsController : ControllerBase
{
    private readonly LocationService _service;

    public LocationsController(LocationService service)
    {
        _service = service;
    }

    /// <summary>Returns a location with all of its events, newest first.</summary>
    [HttpGet("{id:guid}", Name = "GetLocation")]
    [ProducesResponseType(typeof(LocationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<LocationDto> Get(Guid id, CancellationToken cancellationToken)
    {
        return _service.GetAsync(id, cancellationToken);
    }
}
