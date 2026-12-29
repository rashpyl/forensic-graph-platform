using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.EventSuggestions;

/// <summary>
/// One reason behind a suggestion: a feature group of the model, its effect on the
/// log-odds (positive: towards "related") and the value in words, e.g. "9 minutes apart".
/// </summary>
public sealed record SuggestionFactorDto
{
    public string Factor { get; init; } = string.Empty;
    public double Effect { get; init; }
    public string Text { get; init; } = string.Empty;
}

/// <summary>A suggested related event: a hypothesis from the model, not a recorded link.</summary>
public sealed record EventSuggestionDto
{
    public Guid EventId { get; init; }
    public string Title { get; init; } = string.Empty;
    public EventType EventType { get; init; }
    public DateTime OccurredAt { get; init; }
    public string? Address { get; init; }
    public double Probability { get; init; }
    public IReadOnlyList<SuggestionFactorDto> Factors { get; init; } = Array.Empty<SuggestionFactorDto>();
    public IReadOnlyList<string> SharedWords { get; init; } = Array.Empty<string>();
}

/// <summary>When the model last ran and on how much data.</summary>
public sealed record EventSuggestionRunDto
{
    public DateTime ComputedAt { get; init; }
    public string ModelVersion { get; init; } = string.Empty;
    public int TrainingLinks { get; init; }
    public int TrainingOtherPairs { get; init; }
    public int Candidates { get; init; }
    public int Suggestions { get; init; }
}

/// <summary>The suggestions for one event and the run they come from (<c>null</c> if the model never ran).</summary>
public sealed record EventSuggestionsDto
{
    public EventSuggestionRunDto? Run { get; init; }
    public IReadOnlyList<EventSuggestionDto> Suggestions { get; init; } = Array.Empty<EventSuggestionDto>();
}

/// <summary>A suggestion between two events shown together in the graph.</summary>
public sealed record PredictedEventLinkDto
{
    public Guid EventAId { get; init; }
    public Guid EventBId { get; init; }
    public double Probability { get; init; }
    public IReadOnlyList<SuggestionFactorDto> Factors { get; init; } = Array.Empty<SuggestionFactorDto>();
    public IReadOnlyList<string> SharedWords { get; init; } = Array.Empty<string>();
}
