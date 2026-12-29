using System.Text.Json;
using ForensicGraph.Application.Common;
using ForensicGraph.Application.CrimeEvents;
using ForensicGraph.Application.Security;
using ForensicGraph.Application.Suggestions;
using ForensicGraph.Domain.CrimeEvents;

namespace ForensicGraph.Application.EventSuggestions;

/// <summary>
/// Suggested links between events (event-link prediction). The ML module's batch job
/// stores them (<c>ml/fgml/events/suggest.py</c>); this service shows the best of them,
/// leaving out pairs that have been linked or dismissed since. Confirming a suggestion is
/// an ordinary <see cref="CrimeEventService.LinkEventAsync"/>; dismissing one stores a
/// <see cref="DismissedEventSuggestion"/> so the pair is not shown again, even after the
/// next run. Both are audited.
/// </summary>
public sealed class EventSuggestionService
{
    /// <summary>Suggestions shown per event.</summary>
    public const int Shown = 5;

    /// <summary>Lowest probability shown; checked on the generated data (ml/README.md, Event links).</summary>
    public const double MinProbability = 0.3;

    public const int MaxGraphEvents = 300;
    public const int DefaultGraphLimit = 10;
    public const int MaxGraphLimit = 100;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IEventSuggestionRepository _repository;
    private readonly ICrimeEventRepository _events;
    private readonly ICurrentUser _currentUser;
    private readonly TimeProvider _timeProvider;

    public EventSuggestionService(
        IEventSuggestionRepository repository,
        ICrimeEventRepository events,
        ICurrentUser currentUser,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _events = events;
        _currentUser = currentUser;
        _timeProvider = timeProvider;
    }

    public async Task<EventSuggestionsDto> ForEventAsync(Guid eventId, CancellationToken cancellationToken)
    {
        if (!await _events.ExistsAsync(eventId, cancellationToken))
        {
            throw new NotFoundException(nameof(CrimeEvent), eventId);
        }

        var rows = await _repository.ForEventAsync(eventId, MinProbability, Shown, cancellationToken);
        var run = await _repository.LatestRunAsync(cancellationToken);
        return new EventSuggestionsDto
        {
            Run = run is null ? null : ToDto(run),
            Suggestions = rows.Select(r =>
            {
                var explanation = Parse(r.Explanation);
                return new EventSuggestionDto
                {
                    EventId = r.OtherEventId,
                    Title = r.Title,
                    EventType = r.EventType,
                    OccurredAt = r.OccurredAt,
                    Address = r.Address,
                    Probability = r.Probability,
                    Factors = explanation.Factors,
                    SharedWords = explanation.SharedWords,
                };
            }).ToList(),
        };
    }

    /// <summary>The best suggestions between events shown together in the graph.</summary>
    public async Task<IReadOnlyList<PredictedEventLinkDto>> BetweenAsync(
        IReadOnlyCollection<Guid> eventIds, int limit, CancellationToken cancellationToken)
    {
        if (limit is < 1 or > MaxGraphLimit)
        {
            throw new ValidationFailedException(new[] { $"Limit must be between 1 and {MaxGraphLimit}." });
        }

        var distinct = eventIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinct.Count > MaxGraphEvents)
        {
            throw new ValidationFailedException(new[] { $"At most {MaxGraphEvents} events can be given." });
        }

        if (distinct.Count < 2)
        {
            return Array.Empty<PredictedEventLinkDto>();
        }

        var rows = await _repository.BetweenAsync(distinct, MinProbability, limit, cancellationToken);
        return rows.Select(r =>
        {
            var explanation = Parse(r.Explanation);
            return new PredictedEventLinkDto
            {
                EventAId = r.EventAId,
                EventBId = r.EventBId,
                Probability = r.Probability,
                Factors = explanation.Factors,
                SharedWords = explanation.SharedWords,
            };
        }).ToList();
    }

    public async Task<EventSuggestionRunDto?> LatestRunAsync(CancellationToken cancellationToken)
    {
        var run = await _repository.LatestRunAsync(cancellationToken);
        return run is null ? null : ToDto(run);
    }

    /// <summary>
    /// Records that an analyst rejected the suggestion of this pair. Repeating it changes
    /// nothing; a pair that is already linked is rejected with 409 Conflict.
    /// </summary>
    public async Task DismissAsync(Guid eventId, Guid otherEventId, DismissSuggestionDto dto, CancellationToken cancellationToken)
    {
        if (eventId == otherEventId)
        {
            throw new ConflictException("A suggestion always concerns two different events.");
        }

        foreach (var id in new[] { eventId, otherEventId })
        {
            if (!await _events.ExistsAsync(id, cancellationToken))
            {
                throw new NotFoundException(nameof(CrimeEvent), id);
            }
        }

        if (await _repository.LinkedAsync(eventId, otherEventId, cancellationToken))
        {
            throw new ConflictException("These events are already linked.");
        }

        if (await _repository.GetDismissalAsync(eventId, otherEventId, cancellationToken) is not null)
        {
            return;
        }

        await _repository.AddDismissalAsync(
            DismissedEventSuggestion.Create(
                eventId,
                otherEventId,
                dto.Reason,
                _currentUser.UserName ?? throw new InvalidOperationException("Dismissing requires a signed-in user."),
                _timeProvider.GetUtcNow().UtcDateTime),
            cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Withdraws a dismissal, so the pair can be shown again.</summary>
    public async Task RestoreAsync(Guid eventId, Guid otherEventId, CancellationToken cancellationToken)
    {
        var dismissal = await _repository.GetDismissalAsync(eventId, otherEventId, cancellationToken)
            ?? throw new NotFoundException(
                $"No dismissed suggestion between events '{eventId}' and '{otherEventId}' was found.");
        await _repository.RemoveDismissalAsync(dismissal, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
    }

    private static EventSuggestionRunDto ToDto(EventLinkModelRun run) => new()
    {
        ComputedAt = run.ComputedAt,
        ModelVersion = run.ModelVersion,
        TrainingLinks = run.TrainingPositives,
        TrainingOtherPairs = run.TrainingNegatives,
        Candidates = run.Candidates,
        Suggestions = run.Suggestions,
    };

    private static Explanation Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Explanation>(json, Json) ?? Explanation.Empty;
        }
        catch (JsonException)
        {
            // A malformed row from the job should not break the page; it just has no reasons.
            return Explanation.Empty;
        }
    }

    /// <summary>The JSON the job writes; missing parts stay empty.</summary>
    private sealed class Explanation
    {
        public static readonly Explanation Empty = new();

        public List<SuggestionFactorDto> Factors { get; set; } = new();

        public List<string> SharedWords { get; set; } = new();
    }
}
