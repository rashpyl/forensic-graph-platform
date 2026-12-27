using ForensicGraph.Application.Common;
using ForensicGraph.Application.Persons;
using ForensicGraph.Domain.Persons;
using ForensicGraph.Application.Security;
using ForensicGraph.Application.Suggestions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ForensicGraph.Api.Controllers;

/// <summary>
/// HTTP surface for the <see cref="Person"/> aggregate.
/// The list endpoint doubles as the autocomplete backend for the map UI:
/// pass <c>?q=</c> to substring-match against the concatenated full name.
/// Associations between persons are a sub-resource: <c>/api/persons/{id}/associations</c>,
/// where an existing association is addressed by the other person's id.
/// Suggested associations (link prediction) are <c>/api/persons/{id}/suggestions</c>.
/// </summary>
[ApiController]
[Route("api/persons")]
[Produces("application/json")]
public sealed class PersonsController : ControllerBase
{
    private readonly PersonService _service;
    private readonly PersonAssociationService _associations;
    private readonly LinkSuggestionService _suggestions;

    public PersonsController(
        PersonService service,
        PersonAssociationService associations,
        LinkSuggestionService suggestions)
    {
        _service = service;
        _associations = associations;
        _suggestions = suggestions;
    }

    /// <summary>
    /// Returns a paged list of persons, optionally filtered by autocomplete query,
    /// each with the number of their events and the most recent one.
    /// </summary>
    [HttpGet(Name = "ListPersons")]
    [ProducesResponseType(typeof(PagedResult<PersonListItemDto>), StatusCodes.Status200OK)]
    public Task<PagedResult<PersonListItemDto>> List(
        [FromQuery] PersonListQuery query,
        CancellationToken cancellationToken)
    {
        return _service.ListAsync(query, cancellationToken);
    }

    /// <summary>Returns a single person.</summary>
    [HttpGet("{id:guid}", Name = "GetPerson")]
    [ProducesResponseType(typeof(PersonDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<PersonDto> Get(Guid id, CancellationToken cancellationToken)
    {
        return _service.GetAsync(id, cancellationToken);
    }

    /// <summary>Creates a new person.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(typeof(PersonDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PersonDto>> Create(
        [FromBody] PersonWriteDto body,
        CancellationToken cancellationToken)
    {
        var created = await _service.CreateAsync(body, cancellationToken);
        return CreatedAtRoute("GetPerson", new { id = created.Id }, created);
    }

    /// <summary>Fully replaces a person.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(typeof(PersonDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<PersonDto> Update(
        Guid id,
        [FromBody] PersonWriteDto body,
        CancellationToken cancellationToken)
    {
        return _service.UpdateAsync(id, body, cancellationToken);
    }

    /// <summary>Deletes a person. Their assignments to events and associations are removed by cascade.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _service.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Returns the associations of a person, strongest first.</summary>
    [HttpGet("{id:guid}/associations", Name = "ListPersonAssociations")]
    [ProducesResponseType(typeof(IReadOnlyList<PersonAssociationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<PersonAssociationDto>> ListAssociations(Guid id, CancellationToken cancellationToken)
    {
        return _associations.ListAsync(id, cancellationToken);
    }

    /// <summary>
    /// Associates this person with <c>otherPersonId</c>. The association is undirected:
    /// it also appears in the other person's list. Self-associations and an already
    /// associated pair (in either order) are rejected with 409 Conflict.
    /// </summary>
    [HttpPost("{id:guid}/associations")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(typeof(PersonAssociationDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PersonAssociationDto>> CreateAssociation(
        Guid id,
        [FromBody] PersonAssociationWriteDto body,
        CancellationToken cancellationToken)
    {
        var created = await _associations.CreateAsync(id, body, cancellationToken);
        return CreatedAtRoute("ListPersonAssociations", new { id }, created);
    }

    /// <summary>Changes the type, confidence and note of an association. The pair itself cannot be changed.</summary>
    [HttpPut("{id:guid}/associations/{otherId:guid}")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(typeof(PersonAssociationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<PersonAssociationDto> UpdateAssociation(
        Guid id,
        Guid otherId,
        [FromBody] PersonAssociationWriteDto body,
        CancellationToken cancellationToken)
    {
        return _associations.UpdateAsync(id, otherId, body, cancellationToken);
    }

    /// <summary>Removes the association between this person and <paramref name="otherId"/>.</summary>
    [HttpDelete("{id:guid}/associations/{otherId:guid}")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAssociation(Guid id, Guid otherId, CancellationToken cancellationToken)
    {
        await _associations.DeleteAsync(id, otherId, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Suggested associates of a person, best first: persons without a recorded association
    /// who share contacts in the co-offending graph, ranked by Adamic–Adar. Computed on
    /// request and never stored. Each suggestion lists the common contacts behind it.
    /// Pairs dismissed by an analyst are left out.
    /// </summary>
    [HttpGet("{id:guid}/suggestions", Name = "ListPersonSuggestions")]
    [ProducesResponseType(typeof(IReadOnlyList<LinkSuggestionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<LinkSuggestionDto>> ListSuggestions(
        Guid id,
        [FromQuery] int limit = LinkSuggestionService.DefaultLimit,
        CancellationToken cancellationToken = default)
    {
        return _suggestions.ForPersonAsync(id, limit, cancellationToken);
    }

    /// <summary>
    /// Rejects the suggestion that <paramref name="otherId"/> is an associate of this person;
    /// the pair is no longer suggested. Repeating the call changes nothing. To confirm a
    /// suggestion instead, create the association.
    /// </summary>
    [HttpPost("{id:guid}/suggestions/{otherId:guid}/dismissal")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DismissSuggestion(
        Guid id,
        Guid otherId,
        [FromBody] DismissSuggestionDto body,
        CancellationToken cancellationToken)
    {
        await _suggestions.DismissAsync(id, otherId, body, cancellationToken);
        return NoContent();
    }

    /// <summary>Withdraws a dismissal, so the pair can be suggested again.</summary>
    [HttpDelete("{id:guid}/suggestions/{otherId:guid}/dismissal")]
    [Authorize(Policy = Policies.CanEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RestoreSuggestion(Guid id, Guid otherId, CancellationToken cancellationToken)
    {
        await _suggestions.RestoreAsync(id, otherId, cancellationToken);
        return NoContent();
    }
}
