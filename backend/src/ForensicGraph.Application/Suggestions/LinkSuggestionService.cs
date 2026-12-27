using ForensicGraph.Application.Common;
using ForensicGraph.Application.Persons;
using ForensicGraph.Application.Security;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Suggestions;

/// <summary>
/// Suggested associations between persons (link prediction). Suggestions are computed on
/// every request by <see cref="LinkSuggestionScorer"/> and never stored, so they always
/// reflect the current data and cannot be mistaken for recorded facts. Confirming a
/// suggestion is an ordinary <see cref="PersonAssociationService.CreateAsync"/>; dismissing
/// one stores a <see cref="DismissedSuggestion"/> so the pair is not suggested again.
/// Both changes are written to the audit log.
/// </summary>
public sealed class LinkSuggestionService
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 50;

    /// <summary>Most persons the graph page may ask about at once (the graph's node limit).</summary>
    public const int MaxGraphPersons = 300;

    /// <summary>
    /// Pairs returned for the graph by default. Among 300 persons of one neighbourhood there
    /// are typically hundreds of candidate pairs; drawn all at once they would hide the graph.
    /// </summary>
    public const int DefaultGraphLimit = 20;
    public const int MaxGraphLimit = 100;

    /// <summary>Common contacts listed per suggestion; the count of all of them is returned too.</summary>
    public const int MaxCommonContacts = 5;

    private readonly ILinkSuggestionRepository _repository;
    private readonly IPersonRepository _personRepository;
    private readonly IPersonAssociationRepository _associationRepository;
    private readonly ICurrentUser _currentUser;
    private readonly TimeProvider _timeProvider;

    public LinkSuggestionService(
        ILinkSuggestionRepository repository,
        IPersonRepository personRepository,
        IPersonAssociationRepository associationRepository,
        ICurrentUser currentUser,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _personRepository = personRepository;
        _associationRepository = associationRepository;
        _currentUser = currentUser;
        _timeProvider = timeProvider;
    }

    /// <summary>The best <paramref name="limit"/> suggested associates of a person.</summary>
    public async Task<IReadOnlyList<LinkSuggestionDto>> ForPersonAsync(
        Guid personId,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit is < 1 or > MaxLimit)
        {
            throw new ValidationFailedException(new[] { $"Limit must be between 1 and {MaxLimit}." });
        }

        _ = await _personRepository.GetByIdAsync(personId, cancellationToken)
            ?? throw new NotFoundException(nameof(Person), personId);

        var sources = new[] { personId };
        var scored = (await ScoreAsync(sources, targets: null, cancellationToken)).Take(limit).ToList();
        var names = await NamesAsync(scored, cancellationToken);
        return scored.Select(s => ToDto(s, names)).ToList();
    }

    /// <summary>
    /// The best <paramref name="limit"/> suggestions between persons shown together in the
    /// graph, one per unordered pair (<see cref="PredictedLinkDto.PersonAId"/> is the smaller id).
    /// </summary>
    public async Task<IReadOnlyList<PredictedLinkDto>> BetweenAsync(
        IReadOnlyCollection<Guid> personIds,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit is < 1 or > MaxGraphLimit)
        {
            throw new ValidationFailedException(new[] { $"Limit must be between 1 and {MaxGraphLimit}." });
        }

        var distinct = personIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinct.Count > MaxGraphPersons)
        {
            throw new ValidationFailedException(new[] { $"At most {MaxGraphPersons} persons can be given." });
        }

        if (distinct.Count < 2)
        {
            return Array.Empty<PredictedLinkDto>();
        }

        var scored = (await ScoreAsync(distinct, distinct.ToHashSet(), cancellationToken))
            .Where(s => s.Source.CompareTo(s.Candidate) < 0)
            .OrderByDescending(s => s.Score)
            .ThenByDescending(s => s.SharedOffenceEvents)
            .ThenBy(s => s.Source)
            .ThenBy(s => s.Candidate)
            .Take(limit)
            .ToList();
        var names = await NamesAsync(scored, cancellationToken);
        return scored
            .Select(s => new PredictedLinkDto { PersonAId = s.Source, Suggestion = ToDto(s, names) })
            .ToList();
    }

    /// <summary>
    /// Records that an analyst rejected the suggestion of this pair. Dismissing an already
    /// dismissed pair changes nothing. A pair with a recorded association is rejected with
    /// 409 Conflict: there is nothing left to suggest.
    /// </summary>
    public async Task DismissAsync(
        Guid personId,
        Guid otherPersonId,
        DismissSuggestionDto dto,
        CancellationToken cancellationToken)
    {
        if (personId == otherPersonId)
        {
            throw new ConflictException("A suggestion always concerns two different persons.");
        }

        _ = await _personRepository.GetByIdAsync(personId, cancellationToken)
            ?? throw new NotFoundException(nameof(Person), personId);
        _ = await _personRepository.GetByIdAsync(otherPersonId, cancellationToken)
            ?? throw new NotFoundException(nameof(Person), otherPersonId);

        if (await _associationRepository.GetAsync(personId, otherPersonId, cancellationToken) is not null)
        {
            throw new ConflictException("These persons are already associated.");
        }

        if (await _repository.GetDismissalAsync(personId, otherPersonId, cancellationToken) is not null)
        {
            return;
        }

        var dismissal = DismissedSuggestion.Create(
            personId,
            otherPersonId,
            dto.Reason,
            _currentUser.UserName ?? throw new InvalidOperationException("Dismissing requires a signed-in user."),
            _timeProvider.GetUtcNow().UtcDateTime);
        await _repository.AddDismissalAsync(dismissal, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Removes a dismissal, so the pair can be suggested again.</summary>
    public async Task RestoreAsync(Guid personId, Guid otherPersonId, CancellationToken cancellationToken)
    {
        var dismissal = await _repository.GetDismissalAsync(personId, otherPersonId, cancellationToken)
            ?? throw new NotFoundException(
                $"No dismissed suggestion between persons '{personId}' and '{otherPersonId}' was found.");
        await _repository.RemoveDismissalAsync(dismissal, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<ScoredSuggestion>> ScoreAsync(
        IReadOnlyCollection<Guid> sources,
        IReadOnlySet<Guid>? targets,
        CancellationToken cancellationToken)
    {
        // Two reads: the edges of the sources, then the edges of their neighbours, which
        // give the neighbours' degrees and the persons at distance 2.
        var edges = new List<PersonEdgeRow>(await _repository.EdgesFromAsync(sources, cancellationToken));
        var loaded = sources.ToHashSet();
        var neighbours = edges.Select(e => e.To).Where(loaded.Add).ToList();
        if (neighbours.Count > 0)
        {
            edges.AddRange(await _repository.EdgesFromAsync(neighbours, cancellationToken));
        }

        var dismissed = await _repository.DismissedPairsAsync(sources, cancellationToken);
        return LinkSuggestionScorer.Score(sources, edges, dismissed, targets);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(
        IReadOnlyCollection<ScoredSuggestion> scored,
        CancellationToken cancellationToken)
    {
        var ids = scored
            .SelectMany(s => s.CommonContacts.Take(MaxCommonContacts).Select(c => c.PersonId).Append(s.Candidate))
            .Distinct()
            .ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var persons = await _personRepository.GetManyAsync(ids, cancellationToken);
        return persons.ToDictionary(p => p.Id, p => $"{p.FirstName} {p.LastName}");
    }

    private static LinkSuggestionDto ToDto(ScoredSuggestion s, IReadOnlyDictionary<Guid, string> names) => new()
    {
        PersonId = s.Candidate,
        PersonName = names.GetValueOrDefault(s.Candidate, string.Empty),
        Score = Math.Round(s.Score, 4),
        SharedOffenceEvents = s.SharedOffenceEvents,
        CommonContactCount = s.CommonContacts.Count,
        CommonContacts = s.CommonContacts
            .Take(MaxCommonContacts)
            .Select(c => new CommonContactDto
            {
                PersonId = c.PersonId,
                PersonName = names.GetValueOrDefault(c.PersonId, string.Empty),
                Weight = Math.Round(c.Weight, 4),
                ToPerson = ToDto(c.ToSource),
                ToSuggested = ToDto(c.ToCandidate),
            })
            .ToList(),
    };

    private static PersonLinkDto ToDto(PersonLink link) => new()
    {
        AssociationType = link.AssociationType,
        SharedOffenceEvents = link.SharedOffenceEvents,
    };
}
