namespace ForensicGraph.Application.Persons;

/// <summary>
/// A person in the list and in autocomplete: the full person plus a short event
/// history, so namesakes can be told apart.
/// </summary>
public sealed record PersonListItemDto : PersonDto
{
    public PersonListItemDto(PersonDto person)
        : base(person)
    {
    }

    /// <summary>Number of distinct events the person takes part in, in any role.</summary>
    public int EventCount { get; init; }

    /// <summary>The person's most recent event by date, or <c>null</c> without events.</summary>
    public PersonLastEventDto? LastEvent { get; init; }
}

public sealed record PersonLastEventDto(Guid Id, string Title, string? Address, DateTime OccurredAt);

/// <summary>One row of <see cref="IPersonRepository.ListAsync"/>.</summary>
public sealed record PersonListRow(Domain.Persons.Person Person, int EventCount, PersonLastEventDto? LastEvent);
