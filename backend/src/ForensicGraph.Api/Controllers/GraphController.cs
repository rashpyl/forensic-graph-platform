using ForensicGraph.Application.Graph;
using ForensicGraph.Application.EventSuggestions;
using ForensicGraph.Application.Forecasts;
using ForensicGraph.Application.Suggestions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ForensicGraph.Api.Controllers;

/// <summary>
/// Read-only graph queries for the Graph page. Open to every signed-in user: graph nodes
/// carry no sensitive fields (passports and phones are not part of them).
/// </summary>
[ApiController]
[Route("api/graph")]
[Produces("application/json")]
public sealed class GraphController : ControllerBase
{
    private readonly GraphService _service;
    private readonly LinkSuggestionService _suggestions;
    private readonly EventSuggestionService _eventSuggestions;
    private readonly ForecastService _forecasts;

    public GraphController(
        GraphService service, LinkSuggestionService suggestions, EventSuggestionService eventSuggestions, ForecastService forecasts)
    {
        _service = service;
        _suggestions = suggestions;
        _eventSuggestions = eventSuggestions;
        _forecasts = forecasts;
    }

    /// <summary>
    /// Returns the nodes within <c>depth</c> edges of <c>node</c> (at most <c>limit</c>,
    /// nearest first) and the edges between them.
    /// </summary>
    [HttpGet("neighborhood", Name = "GetGraphNeighborhood")]
    [ProducesResponseType(typeof(GraphDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<GraphDto> Neighborhood([FromQuery] GraphNeighborhoodQuery query, CancellationToken cancellationToken)
    {
        return _service.GetNeighborhoodAsync(query, cancellationToken);
    }

    /// <summary>
    /// Returns the shortest path between <c>from</c> and <c>to</c> of at most <c>maxDepth</c>
    /// edges (1–6). No such path is not an error: the response has <c>found: false</c>.
    /// <c>ignorePlacesAndOfficers=true</c> keeps the path off places and officer-only persons.
    /// </summary>
    [HttpGet("path", Name = "GetGraphPath")]
    [ProducesResponseType(typeof(GraphPathDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<GraphPathDto> ShortestPath([FromQuery] GraphPathQuery query, CancellationToken cancellationToken)
    {
        return _service.GetPathAsync(query, cancellationToken);
    }

    /// <summary>
    /// The best suggested associations between the given persons (the persons currently shown
    /// in the graph), one per pair: <c>limit</c> pairs, 20 by default, at most 100. A read,
    /// but sent as POST: up to 300 ids do not fit into a URL.
    /// </summary>
    [HttpPost("suggestions", Name = "GetGraphSuggestions")]
    [ProducesResponseType(typeof(IReadOnlyList<PredictedLinkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IReadOnlyList<PredictedLinkDto>> Suggestions(
        [FromBody] GraphSuggestionsRequest body,
        CancellationToken cancellationToken)
    {
        return _suggestions.BetweenAsync(
            body.PersonIds ?? Array.Empty<Guid>(),
            body.Limit ?? LinkSuggestionService.DefaultGraphLimit,
            cancellationToken);
    }

    /// <summary>
    /// The best suggested links between the given events (the events shown in the graph),
    /// from the event-link model: <c>limit</c> pairs, 10 by default, at most 100. Sent as
    /// POST because up to 300 ids do not fit into a URL.
    /// </summary>
    [HttpPost("event-suggestions", Name = "GetGraphEventSuggestions")]
    [ProducesResponseType(typeof(IReadOnlyList<PredictedEventLinkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IReadOnlyList<PredictedEventLinkDto>> EventSuggestions(
        [FromBody] GraphEventSuggestionsRequest body,
        CancellationToken cancellationToken)
    {
        return _eventSuggestions.BetweenAsync(
            body.EventIds ?? Array.Empty<Guid>(),
            body.Limit ?? EventSuggestionService.DefaultGraphLimit,
            cancellationToken);
    }

    /// <summary>
    /// Possible next events of the cases the given events belong to (the events shown in the
    /// graph): those at least 10 % likely within 30 days, most likely first, at most 10.
    /// </summary>
    [HttpPost("forecasts", Name = "GetGraphForecasts")]
    [ProducesResponseType(typeof(GraphForecastsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<GraphForecastsDto> Forecasts([FromBody] GraphForecastsRequest body, CancellationToken cancellationToken)
    {
        return _forecasts.ForGraphAsync(body.EventIds ?? Array.Empty<Guid>(), cancellationToken);
    }
}

/// <summary>Body of <c>POST /api/graph/forecasts</c>.</summary>
public sealed record GraphForecastsRequest
{
    public IReadOnlyList<Guid>? EventIds { get; init; }
}

/// <summary>Body of <c>POST /api/graph/event-suggestions</c>.</summary>
public sealed record GraphEventSuggestionsRequest
{
    public IReadOnlyList<Guid>? EventIds { get; init; }

    /// <summary>Number of pairs to return; 10 if omitted.</summary>
    public int? Limit { get; init; }
}

/// <summary>Body of <c>POST /api/graph/suggestions</c>.</summary>
public sealed record GraphSuggestionsRequest
{
    public IReadOnlyList<Guid>? PersonIds { get; init; }

    /// <summary>Number of pairs to return; 20 if omitted.</summary>
    public int? Limit { get; init; }
}
