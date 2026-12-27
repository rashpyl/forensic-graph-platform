using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Suggestions;

/// <summary>
/// One edge of the person graph used for suggestions, read from the source person's side.
/// Either a recorded association (<see cref="AssociationType"/> set) or one event in which
/// both persons were Suspect or Perpetrator (<see cref="EventId"/> set).
/// </summary>
public sealed record PersonEdgeRow(Guid From, Guid To, AssociationType? AssociationType, Guid? EventId);

/// <summary>How two persons are connected in the suggestion graph.</summary>
public sealed record PersonLink(AssociationType? AssociationType, int SharedOffenceEvents);

/// <summary>A common contact of the two persons of a suggestion and its Adamic–Adar weight.</summary>
public sealed record CommonContact(Guid PersonId, double Weight, PersonLink ToSource, PersonLink ToCandidate);

/// <summary>A scored pair: <see cref="Candidate"/> is suggested as an associate of <see cref="Source"/>.</summary>
public sealed record ScoredSuggestion(
    Guid Source,
    Guid Candidate,
    double Score,
    int SharedOffenceEvents,
    IReadOnlyList<CommonContact> CommonContacts);

/// <summary>
/// Adamic–Adar on the co-offending graph (G-co-offend in the thesis and in <c>ml/</c>):
/// persons are connected by a recorded association or by an event in which both were
/// Suspect or Perpetrator. Victims, witnesses, reporters and officers do not connect
/// anyone, so an officer who met hundreds of persons is not a common contact.
/// <para>
/// A candidate of person <c>s</c> is a person <c>c ≠ s</c> without a recorded association
/// with <c>s</c> who is at distance 2 (a common contact) or offended together with
/// <c>s</c>. The score is <c>Σ 1 / ln deg(w)</c> over the common contacts <c>w</c>, where
/// <c>deg</c> counts distinct neighbours. A common contact always has degree ≥ 2, so the
/// logarithm is positive. This is the rule of <c>ml/fgml/candidates.py</c> and
/// <c>ml/fgml/scores.py</c>; the experiments chose it for the application.
/// </para>
/// The scorer is pure: the caller passes every edge of the source persons and of their
/// neighbours, so that the degree of each common contact is complete.
/// </summary>
public static class LinkSuggestionScorer
{
    /// <summary>Roles that connect two persons of one event.</summary>
    public static readonly IReadOnlyList<EventRole> OffenderRoles = new[] { EventRole.Suspect, EventRole.Perpetrator };

    /// <param name="sources">Persons to find suggestions for.</param>
    /// <param name="edges">Edges whose <see cref="PersonEdgeRow.From"/> is a source or a neighbour of a source.</param>
    /// <param name="dismissed">Pairs already rejected by an analyst, stored in <see cref="PersonAssociation.OrderPair"/> order.</param>
    /// <param name="targets">If given, only candidates from this set are returned.</param>
    /// <returns>Suggestions per source, best first: by score, then by shared offence events, then by id.</returns>
    public static IReadOnlyList<ScoredSuggestion> Score(
        IEnumerable<Guid> sources,
        IEnumerable<PersonEdgeRow> edges,
        IReadOnlySet<(Guid A, Guid B)> dismissed,
        IReadOnlySet<Guid>? targets = null)
    {
        var graph = BuildAdjacency(edges);
        var results = new List<ScoredSuggestion>();

        foreach (var source in sources.Distinct())
        {
            if (!graph.TryGetValue(source, out var neighbours))
            {
                continue;
            }

            var common = new Dictionary<Guid, List<Guid>>();
            foreach (var (contact, _) in neighbours)
            {
                if (!graph.TryGetValue(contact, out var contactNeighbours))
                {
                    throw new ArgumentException(
                        $"The edges of neighbour '{contact}' are missing; the degree would be wrong.", nameof(edges));
                }

                foreach (var candidate in contactNeighbours.Keys)
                {
                    if (candidate != source)
                    {
                        GetOrAdd(common, candidate).Add(contact);
                    }
                }
            }

            // Offended together but without a common contact: still a candidate, with score 0.
            foreach (var (other, link) in neighbours)
            {
                if (link.Type is null)
                {
                    GetOrAdd(common, other);
                }
            }

            foreach (var (candidate, contacts) in common)
            {
                var direct = neighbours.GetValueOrDefault(candidate);
                if (direct?.Type is not null
                    || dismissed.Contains(PersonAssociation.OrderPair(source, candidate))
                    || (targets is not null && !targets.Contains(candidate)))
                {
                    continue;
                }

                var commonContacts = contacts
                    .Select(w => new CommonContact(
                        w,
                        1.0 / Math.Log(graph[w].Count),
                        neighbours[w].ToLink(),
                        graph[w][candidate].ToLink()))
                    .OrderByDescending(c => c.Weight)
                    .ThenBy(c => c.PersonId)
                    .ToList();

                results.Add(new ScoredSuggestion(
                    source,
                    candidate,
                    commonContacts.Sum(c => c.Weight),
                    direct?.Events.Count ?? 0,
                    commonContacts));
            }
        }

        return results
            .OrderBy(r => r.Source)
            .ThenByDescending(r => r.Score)
            .ThenByDescending(r => r.SharedOffenceEvents)
            .ThenBy(r => r.Candidate)
            .ToList();
    }

    private static Dictionary<Guid, Dictionary<Guid, EdgeInfo>> BuildAdjacency(IEnumerable<PersonEdgeRow> edges)
    {
        var graph = new Dictionary<Guid, Dictionary<Guid, EdgeInfo>>();
        foreach (var edge in edges)
        {
            if (edge.From == edge.To)
            {
                continue;
            }

            var neighbours = GetOrAdd(graph, edge.From);
            var info = GetOrAdd(neighbours, edge.To);
            if (edge.AssociationType is { } type)
            {
                info.Type = type;
            }

            if (edge.EventId is { } eventId)
            {
                info.Events.Add(eventId);
            }
        }

        return graph;
    }

    private static TValue GetOrAdd<TValue>(Dictionary<Guid, TValue> map, Guid key)
        where TValue : new()
    {
        if (!map.TryGetValue(key, out var value))
        {
            value = new TValue();
            map[key] = value;
        }

        return value;
    }

    private sealed class EdgeInfo
    {
        public AssociationType? Type { get; set; }

        public HashSet<Guid> Events { get; } = new();

        public PersonLink ToLink() => new(Type, Events.Count);
    }
}
