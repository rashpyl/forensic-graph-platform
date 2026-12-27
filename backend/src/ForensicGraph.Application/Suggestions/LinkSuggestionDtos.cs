using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Suggestions;

/// <summary>
/// How two persons are connected: a recorded association of <see cref="AssociationType"/>,
/// and/or <see cref="SharedOffenceEvents"/> events in which both were Suspect or Perpetrator.
/// </summary>
public sealed record PersonLinkDto
{
    public AssociationType? AssociationType { get; init; }
    public int SharedOffenceEvents { get; init; }
}

/// <summary>A common contact behind a suggestion: who it is and how each of the two persons is connected to them.</summary>
public sealed record CommonContactDto
{
    public Guid PersonId { get; init; }
    public string PersonName { get; init; } = string.Empty;

    /// <summary>Adamic–Adar contribution, <c>1 / ln(number of contacts of this person)</c>.</summary>
    public double Weight { get; init; }

    /// <summary>The link between the person the suggestion is for and this contact.</summary>
    public PersonLinkDto ToPerson { get; init; } = new();

    /// <summary>The link between the suggested person and this contact.</summary>
    public PersonLinkDto ToSuggested { get; init; } = new();
}

/// <summary>
/// A suggested association, computed on request and never stored. It is a hypothesis
/// for an analyst to check, not a recorded fact.
/// </summary>
public sealed record LinkSuggestionDto
{
    /// <summary>The suggested person.</summary>
    public Guid PersonId { get; init; }
    public string PersonName { get; init; } = string.Empty;

    /// <summary>Adamic–Adar score: the sum of the weights of all common contacts.</summary>
    public double Score { get; init; }

    /// <summary>Events in which the two persons were both Suspect or Perpetrator.</summary>
    public int SharedOffenceEvents { get; init; }

    /// <summary>Number of all common contacts; <see cref="CommonContacts"/> holds the strongest ones.</summary>
    public int CommonContactCount { get; init; }

    public IReadOnlyList<CommonContactDto> CommonContacts { get; init; } = Array.Empty<CommonContactDto>();
}

/// <summary>A suggestion between two persons shown together in the graph; <see cref="Suggestion"/> describes <c>PersonB</c> as seen from <see cref="PersonAId"/>.</summary>
public sealed record PredictedLinkDto
{
    public Guid PersonAId { get; init; }
    public LinkSuggestionDto Suggestion { get; init; } = new();
}

/// <summary>Body of a dismissal: the analyst's optional reason.</summary>
public sealed record DismissSuggestionDto
{
    public string? Reason { get; init; }
}
