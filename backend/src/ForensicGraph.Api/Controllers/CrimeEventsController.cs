using ForensicGraph.Application.Analysis;
using ForensicGraph.Application.Common;
using ForensicGraph.Application.Forecasts;
using ForensicGraph.Application.CrimeEvents;
using ForensicGraph.Application.EventSuggestions;
using ForensicGraph.Application.Suggestions;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Application.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ForensicGraph.Api.Controllers;

/// <summary>
/// HTTP surface for the <see cref="CrimeEvent"/> aggregate:
/// CRUD on the event itself plus the two sub-resource families used by the
/// map UI — person assignments and event-to-event links. All server-managed
/// fields (id, timestamps) come from <see cref="CrimeEventService"/>; the
/// <see cref="CrimeEventWriteDto"/> intentionally omits them so clients cannot
/// forge server state.
/// </summary>
[ApiController]
[Route("api/events")]
[Produces("application/json")]
public sealed class CrimeEventsController : ControllerBase
{
    private readonly CrimeEventService _service;
    private readonly EventSuggestionService _suggestions;
    private readonly AnalysisService _analysis;
    private readonly ForecastService _forecasts;

    public CrimeEventsController(CrimeEventService service, EventSuggestionService suggestions, AnalysisService analysis, ForecastService forecasts)
    {
        _service = service;
        _suggestions = suggestions;
        _analysis = analysis;
        _forecasts = forecasts;
    }

    /// <summary>Returns a paged list of crime events filtered by date range, severity and event type.</summary>
    [HttpGet(Name = "ListCrimeEvents")]
    [ProducesResponseType(typeof(PagedResult<CrimeEventDto>), StatusCodes.Status200OK)]
    public Task<PagedResult<CrimeEventDto>> List(
        [FromQuery] CrimeEventListQuery query,
        CancellationToken cancellationToken)
    {
        return _service.ListAsync(query, cancellationToken);
    }

    /// <summary>
    /// Returns every geolocated event as a light map marker, without paging. Filtered by
    /// date range and event type; capped at <see cref="MapPointsQuery.MaxPoints"/> newest events.
    /// </summary>
    [HttpGet("map-points", Name = "ListMapPoints")]
    [ProducesResponseType(typeof(MapPointsResult), StatusCodes.Status200OK)]
    public Task<MapPointsResult> MapPoints(
        [FromQuery] MapPointsQuery query,
        CancellationToken cancellationToken)
    {
        return _service.ListMapPointsAsync(query, cancellationToken);
    }

    /// <summary>Returns a single crime event with its assigned persons and outgoing links.</summary>
    [HttpGet("{id:guid}", Name = "GetCrimeEvent")]
    [ProducesResponseType(typeof(CrimeEventDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<CrimeEventDto> Get(Guid id, CancellationToken cancellationToken)
    {
        return _service.GetAsync(id, cancellationToken);
    }

    /// <summary>Creates a new crime event and returns the persisted representation.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(typeof(CrimeEventDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CrimeEventDto>> Create(
        [FromBody] CrimeEventWriteDto body,
        CancellationToken cancellationToken)
    {
        var created = await _service.CreateAsync(body, cancellationToken);
        return CreatedAtRoute("GetCrimeEvent", new { id = created.Id }, created);
    }

    /// <summary>Fully replaces a crime event.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(typeof(CrimeEventDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<CrimeEventDto> Update(
        Guid id,
        [FromBody] CrimeEventWriteDto body,
        CancellationToken cancellationToken)
    {
        return _service.UpdateAsync(id, body, cancellationToken);
    }

    /// <summary>Deletes a crime event. Assignments and both incoming and outgoing links are removed by cascade.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _service.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Assigns a person to this event under a specific role.</summary>
    [HttpPost("{id:guid}/persons")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AssignPerson(
        Guid id,
        [FromBody] AssignPersonRequest body,
        CancellationToken cancellationToken)
    {
        await _service.AssignPersonAsync(id, body.PersonId, body.Role, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Removes a person / role assignment from this event.
    /// The role is part of the composite key on the join, so it is required.
    /// </summary>
    [HttpDelete("{id:guid}/persons/{personId:guid}")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UnassignPerson(
        Guid id,
        Guid personId,
        [FromQuery] EventRole role,
        CancellationToken cancellationToken)
    {
        await _service.UnassignPersonAsync(id, personId, role, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Creates a directed link from this event to another event.
    /// Self-links and duplicate links are rejected with 409 Conflict.
    /// </summary>
    [HttpPost("{id:guid}/links")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> LinkEvent(
        Guid id,
        [FromBody] LinkEventRequest body,
        CancellationToken cancellationToken)
    {
        await _service.LinkEventAsync(id, body.ToEventId, body.Note, cancellationToken);
        return NoContent();
    }

    /// <summary>Removes a directed link from this event to <paramref name="toEventId"/>.</summary>
    [HttpDelete("{id:guid}/links/{toEventId:guid}")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UnlinkEvent(
        Guid id,
        Guid toEventId,
        CancellationToken cancellationToken)
    {
        await _service.UnlinkEventAsync(id, toEventId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// The case of the event: every event joined to it by recorded event links, directly or
    /// through other events (at most 500), oldest first, with time, type and place for the
    /// case analysis.
    /// </summary>
    [HttpGet("{id:guid}/case", Name = "GetEventCase")]
    [ProducesResponseType(typeof(CaseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<CaseDto> GetCase(Guid id, CancellationToken cancellationToken)
    {
        return _analysis.GetCaseAsync(id, cancellationToken);
    }

    /// <summary>
    /// The forecast of the next event of this event's case: the probability of another event
    /// within 7 and 30 days, and its likely type, hours, weekdays and places, from the ML batch
    /// job. <c>forecast</c> is null when the event had no linked events at the time of the run,
    /// <c>run</c> when the job has not run. A hypothesis, never a recorded event.
    /// </summary>
    [HttpGet("{id:guid}/forecast", Name = "GetEventForecast")]
    [ProducesResponseType(typeof(EventForecastDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<EventForecastDto> GetForecast(Guid id, CancellationToken cancellationToken)
    {
        return _forecasts.ForEventAsync(id, cancellationToken);
    }

    /// <summary>
    /// Possibly related events: the best suggestions of the event-link model (at most 5, from
    /// probability 0.3), each with the reasons, and the model run they come from. Pairs linked
    /// or dismissed since the run are left out. Suggestions are hypotheses, never recorded facts.
    /// </summary>
    [HttpGet("{id:guid}/suggestions", Name = "ListEventSuggestions")]
    [ProducesResponseType(typeof(EventSuggestionsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<EventSuggestionsDto> ListSuggestions(Guid id, CancellationToken cancellationToken)
    {
        return _suggestions.ForEventAsync(id, cancellationToken);
    }

    /// <summary>
    /// Rejects the suggestion that <paramref name="otherId"/> is related to this event; the
    /// pair is not shown again. Repeating the call changes nothing. To confirm a suggestion
    /// instead, link the events.
    /// </summary>
    [HttpPost("{id:guid}/suggestions/{otherId:guid}/dismissal")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DismissSuggestion(
        Guid id, Guid otherId, [FromBody] DismissSuggestionDto body, CancellationToken cancellationToken)
    {
        await _suggestions.DismissAsync(id, otherId, body, cancellationToken);
        return NoContent();
    }

    /// <summary>Withdraws a dismissal, so the pair can be shown again.</summary>
    [HttpDelete("{id:guid}/suggestions/{otherId:guid}/dismissal")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RestoreSuggestion(Guid id, Guid otherId, CancellationToken cancellationToken)
    {
        await _suggestions.RestoreAsync(id, otherId, cancellationToken);
        return NoContent();
    }

    /// <summary>The latest run of the event-link model, or 204 No Content if it never ran.</summary>
    [HttpGet("suggestion-runs/latest")]
    [ProducesResponseType(typeof(EventSuggestionRunDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LatestSuggestionRun(CancellationToken cancellationToken)
    {
        var run = await _suggestions.LatestRunAsync(cancellationToken);
        return run is null ? NoContent() : Ok(run);
    }
}
