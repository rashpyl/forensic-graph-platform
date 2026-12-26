import math
from itertools import combinations

import networkx as nx
import pandas as pd
import pytest

from fgml.candidates import candidates, coverage
from fgml.data.synthetic import OFFENDER_ROLES, Dataset, Role
from fgml.graphs import Variant, build, co_participation
from fgml.scores import explain, score

T0 = pd.Timestamp("2026-01-01T00:00:00Z")


def _dataset(participations=(), associations=()) -> Dataset:
    return Dataset(
        "toy",
        events=pd.DataFrame(columns=["event_id", "occurred_at", "created_at", "location_id", "city"]),
        participations=pd.DataFrame(
            [(e, p, int(r), T0) for e, p, r in participations],
            columns=["event_id", "person_id", "role", "created_at"],
        ),
        associations=pd.DataFrame(
            [(a, b, 4, 3, T0) for a, b in associations],
            columns=["person_a", "person_b", "type", "confidence", "created_at"],
        ),
        event_links=pd.DataFrame(columns=["from_event", "to_event", "created_at"]),
    )


# a - b, a - c, b - c, b - d, c - d, d - e: degrees a 2, b 3, c 3, d 3, e 1.
EDGES = [("a", "b"), ("a", "c"), ("b", "c"), ("b", "d"), ("c", "d"), ("d", "e")]

ROLES = [
    ("e1", "p1", Role.SUSPECT),
    ("e1", "p2", Role.PERPETRATOR),
    ("e1", "p3", Role.VICTIM),
    ("e1", "p4", Role.OFFICER),
    ("e2", "p1", Role.SUSPECT),
    ("e2", "p2", Role.WITNESS),
    ("e2", "p2", Role.PERPETRATOR),  # two roles in one event
]


def test_scores_on_a_small_graph():
    graph = build(_dataset(associations=EDGES), Variant.ASSOC)

    rows = score(graph, [("a", "d"), ("b", "e"), ("a", "e")], {("a", "e"): 2}).set_index(["person_a", "person_b"])

    assert rows.loc[("a", "d")].tolist() == pytest.approx([0, 2, 2 / math.log(3), 2 / 3, 2 * 3])
    assert rows.loc[("b", "e")].tolist() == pytest.approx([0, 1, 1 / math.log(3), 1 / 3, 3 * 1])
    assert rows.loc[("a", "e")].tolist() == pytest.approx([2, 0, 0, 0, 2 * 1])


def test_explain_ranks_rare_neighbours_first():
    graph = nx.Graph([("a", "hub"), ("b", "hub"), ("a", "x"), ("b", "x")])
    graph.add_edges_from(("hub", f"n{i}") for i in range(5))

    assert [w for w, _ in explain(graph, "a", "b")] == ["x", "hub"]


def test_co_participation_counts_events_once_per_pair():
    counts = co_participation(_dataset(ROLES).participations, OFFENDER_ROLES)

    assert counts == {("p1", "p2"): 2}


def test_offender_graph_uses_only_suspects_and_perpetrators():
    data = _dataset(ROLES, associations=[("p3", "p4")])

    offend = build(data, Variant.CO_OFFEND)
    co = build(data, Variant.CO)

    assert set(map(frozenset, offend.edges)) == {frozenset(p) for p in [("p1", "p2"), ("p3", "p4")]}
    assert offend["p1"]["p2"] == {"recorded": False, "events": 2}
    assert set(map(frozenset, co.edges)) == {frozenset(p) for p in combinations(["p1", "p2", "p3", "p4"], 2)}
    assert co["p3"]["p4"] == {"recorded": True, "events": 1}


def test_candidates_are_all_pairs_at_distance_two_plus_co_offenders():
    graph = build(_dataset(associations=EDGES), Variant.ASSOC)
    lengths = dict(nx.all_pairs_shortest_path_length(graph))
    at_two = {(a, b) for a, b in combinations(sorted(graph), 2) if lengths[a].get(b) == 2}

    found = candidates(graph, [("e", "a")])

    assert at_two == {("a", "d"), ("b", "e"), ("c", "e")}
    assert found == at_two | {("a", "e")}
    assert coverage(found, [("a", "d"), ("a", "b"), ("x", "y")]) == pytest.approx(1 / 3)


def test_candidates_include_unrecorded_edges_but_not_recorded_ones():
    graph = build(_dataset(ROLES, associations=[("p3", "p4")]), Variant.CO)

    found = candidates(graph)

    assert ("p3", "p4") not in found
    assert found == set(combinations(["p1", "p2", "p3", "p4"], 2)) - {("p3", "p4")}
