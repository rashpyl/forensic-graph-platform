using ForensicGraph.Application.Suggestions;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Application;

/// <summary>
/// Adamic–Adar on a small co-offending graph, with the expected scores worked out by hand:
/// <code>
///   S ─friend─ A ─accomplice─ C
///   S ─e1───── B ─e2───────── C,  B ─e2─ D,  C ─e2─ D
///   S ─e3───── E
/// </code>
/// (letters are persons, <c>e1</c>–<c>e3</c> events in which both were offenders).
/// deg(A) = 2, deg(B) = 3, deg(E) = 1. Candidates of S: C (via A and B), D (via B), and
/// B and E, who offended together with S but share no contact with S (score 0, ordered by id).
/// </summary>
public sealed class LinkSuggestionScorerTests
{
    private static readonly Guid S = Id(1), A = Id(2), B = Id(3), C = Id(4), D = Id(5), E = Id(6);
    private static readonly Guid E1 = Id(101), E2 = Id(102), E3 = Id(103);
    private static readonly IReadOnlySet<(Guid, Guid)> NoneDismissed = new HashSet<(Guid, Guid)>();

    [Fact]
    public void Scores_are_the_sum_of_one_over_log_degree_of_the_common_contacts()
    {
        var result = LinkSuggestionScorer.Score(new[] { S }, Graph(), NoneDismissed);

        Assert.Equal(new[] { C, D, B, E }, result.Select(r => r.Candidate));
        Assert.Equal(1 / Math.Log(2) + 1 / Math.Log(3), result[0].Score, 10);
        Assert.Equal(1 / Math.Log(3), result[1].Score, 10);
        Assert.Equal(0, result[2].Score);
        Assert.Equal(0, result[3].Score);
    }

    [Fact]
    public void Common_contacts_are_explained_strongest_first()
    {
        var c = LinkSuggestionScorer.Score(new[] { S }, Graph(), NoneDismissed).First(r => r.Candidate == C);

        Assert.Equal(new[] { A, B }, c.CommonContacts.Select(x => x.PersonId));
        Assert.Equal(new PersonLink(AssociationType.Friend, 0), c.CommonContacts[0].ToSource);
        Assert.Equal(new PersonLink(AssociationType.Accomplice, 0), c.CommonContacts[0].ToCandidate);
        Assert.Equal(new PersonLink(null, 1), c.CommonContacts[1].ToSource);
        Assert.Equal(new PersonLink(null, 1), c.CommonContacts[1].ToCandidate);
        Assert.Equal(0, c.SharedOffenceEvents);
    }

    [Fact]
    public void Offending_together_without_a_common_contact_is_a_candidate_with_score_zero()
    {
        var e = LinkSuggestionScorer.Score(new[] { S }, Graph(), NoneDismissed).Single(r => r.Candidate == E);

        Assert.Equal(0, e.Score);
        Assert.Equal(1, e.SharedOffenceEvents);
        Assert.Empty(e.CommonContacts);
    }

    [Fact]
    public void Recorded_associations_are_not_suggested()
    {
        // C is now recorded as S's associate. A (recorded) is a common contact of S and B but
        // is not suggested; B, who offended with S but is not recorded, still is.
        var edges = Graph().Concat(Both(S, C, AssociationType.Family, null)).ToList();
        edges.AddRange(Both(A, B, AssociationType.Other, null));

        var result = LinkSuggestionScorer.Score(new[] { S }, edges, NoneDismissed);

        Assert.DoesNotContain(result, r => r.Candidate == C || r.Candidate == A);
        Assert.Contains(result, r => r.Candidate == B);
    }

    [Fact]
    public void Dismissed_pairs_are_left_out_in_either_order()
    {
        var dismissed = new HashSet<(Guid, Guid)> { PersonAssociation.OrderPair(D, S) };

        var result = LinkSuggestionScorer.Score(new[] { S }, Graph(), dismissed);

        Assert.Equal(new[] { C, B, E }, result.Select(r => r.Candidate));
    }

    [Fact]
    public void Targets_restrict_the_candidates_and_pairs_are_scored_from_both_sides()
    {
        var targets = new HashSet<Guid> { S, D };

        var result = LinkSuggestionScorer.Score(new[] { S, D }, Graph(), NoneDismissed, targets);

        Assert.Equal(2, result.Count);
        Assert.All(result, r => Assert.Equal(1 / Math.Log(3), r.Score, 10));
        Assert.Contains(result, r => r.Source == S && r.Candidate == D);
        Assert.Contains(result, r => r.Source == D && r.Candidate == S);
    }

    [Fact]
    public void Several_shared_events_and_roles_count_once_per_neighbour()
    {
        // B and S offended together in two more events; B's degree stays 3.
        var edges = Graph().Concat(Both(S, B, null, Id(104))).Concat(Both(S, B, null, Id(105))).ToList();
        edges.AddRange(Both(S, B, null, E1));

        var result = LinkSuggestionScorer.Score(new[] { S }, edges, NoneDismissed);

        Assert.Equal(1 / Math.Log(3), result.Single(r => r.Candidate == D).Score, 10);
        Assert.Equal(3, result.Single(r => r.Candidate == C).CommonContacts[1].ToSource.SharedOffenceEvents);
    }

    [Fact]
    public void Missing_edges_of_a_neighbour_are_reported_instead_of_a_wrong_degree()
    {
        var onlySource = Graph().Where(e => e.From == S);

        Assert.Throws<ArgumentException>(() => LinkSuggestionScorer.Score(new[] { S }, onlySource, NoneDismissed));
    }

    [Fact]
    public void A_person_without_edges_has_no_suggestions()
    {
        Assert.Empty(LinkSuggestionScorer.Score(new[] { Id(99) }, Graph(), NoneDismissed));
    }

    private static List<PersonEdgeRow> Graph() => new[]
    {
        Both(S, A, AssociationType.Friend, null),
        Both(S, B, null, E1),
        Both(A, C, AssociationType.Accomplice, null),
        Both(B, C, null, E2),
        Both(B, D, null, E2),
        Both(C, D, null, E2),
        Both(S, E, null, E3),
    }.SelectMany(x => x).ToList();

    private static PersonEdgeRow[] Both(Guid x, Guid y, AssociationType? type, Guid? eventId) =>
        new[] { new PersonEdgeRow(x, y, type, eventId), new PersonEdgeRow(y, x, type, eventId) };

    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");
}
