import itertools
import math

import networkx as nx
import numpy as np
import pandas as pd
import pytest

from fgml.candidates import candidates
from fgml.classifier import fit_and_score, fold_of, training_pairs
from fgml.data.synthetic import OFFENDER_ROLES, Dataset, Role
from fgml.features import NO_GAP_DAYS, pair_features, structural
from fgml.graphs import Variant, build, co_participation

DAY = pd.Timestamp("2026-03-01T00:00:00Z")


def test_structural_ignores_the_edge_between_the_pair():
    # a–b recorded; both know c; a also knows d.
    graph = nx.Graph([("a", "b"), ("a", "c"), ("b", "c"), ("a", "d"), ("c", "e")])

    row = structural(graph, [("a", "b")]).iloc[0]

    # N(a)\{b} = {c, d}, N(b)\{a} = {c}: CN 1, union 2, degrees 1 and 2.
    assert row["cn"] == 1
    assert row["aa"] == pytest.approx(1 / math.log(3))
    assert row["jaccard"] == pytest.approx(1 / 2)
    assert (row["deg_min"], row["deg_max"]) == (1, 2)
    # The same pair without the edge gets the same features.
    graph.remove_edge("a", "b")
    assert structural(graph, [("a", "b")]).iloc[0].equals(row)


def _dataset() -> Dataset:
    t = lambda days: DAY + pd.Timedelta(days=days)  # noqa: E731
    events = pd.DataFrame(
        [("e1", t(0), t(0), None, "Brno"), ("e2", t(10), t(10), None, "Praha"), ("e3", t(40), t(40), None, "Brno")],
        columns=["event_id", "occurred_at", "created_at", "location_id", "city"],
    )
    participations = pd.DataFrame(
        [
            ("e1", "a", int(Role.SUSPECT), t(0)),
            ("e1", "b", int(Role.SUSPECT), t(0)),
            ("e2", "b", int(Role.VICTIM), t(10)),
            ("e3", "a", int(Role.SUSPECT), t(40)),
            ("e3", "c", int(Role.WITNESS), t(40)),
        ],
        columns=["event_id", "person_id", "role", "created_at"],
    )
    associations = pd.DataFrame(
        [("a", "d", 3, 3, t(0))], columns=["person_a", "person_b", "type", "confidence", "created_at"]
    )
    links = pd.DataFrame(columns=["from_event", "to_event", "created_at"])
    return Dataset("toy", events, participations, associations, links)


def test_co_occurrence_by_role_city_and_time_gap():
    data = _dataset()
    graphs = {v: nx.Graph() for v in (Variant.ASSOC, Variant.CO_OFFEND)}
    for g in graphs.values():
        g.add_nodes_from("abcd")
    offend = {("a", "b"): 1}
    co_any = {("a", "b"): 1, ("a", "c"): 1}

    x = pair_features(data, graphs, offend, co_any, [("a", "b"), ("a", "c"), ("b", "c"), ("a", "d")])

    assert x["co_offend"].tolist() == [1, 0, 0, 0]
    assert x["co_other"].tolist() == [0, 1, 0, 0]
    # Latest events: a e3 Brno, b e2 Praha, c e3 Brno, d none.
    assert x["same_city"].tolist() == [0, 1, 0, 0]
    # a: days 0, 40; b: 0, 10; c: 40; d: no events.
    assert x["gap_days"].tolist() == [0, 0, 30, NO_GAP_DAYS]


def test_training_pairs_and_folds_are_deterministic():
    recorded = [("a", "b"), ("c", "d")]
    pool = [(f"p{i}", f"q{i}") for i in range(50)] + [("a", "b")]

    pairs, labels = training_pairs(recorded, pool, seed=1)

    assert pairs[:2] == recorded and labels[:2].all() and not labels[2:].any()
    assert len(pairs) == 2 + 20 and ("a", "b") not in pairs[2:]
    assert pairs == training_pairs(recorded, pool, seed=1)[0]
    assert (fold_of(pool) == fold_of(pool)).all() and set(fold_of(pool)) == {0, 1, 2, 3, 4}


class _NoTruth:
    """Stands in for GroundTruth and fails on any use."""

    def __getattr__(self, name):
        raise AssertionError(f"the classifier read the ground truth ({name})")


def _crews(truth) -> Dataset:
    rng = np.random.default_rng(0)
    crews = [[f"c{c}m{m}" for m in range(5)] for c in range(8)]
    events, parts, assoc = [], [], []
    for i in range(60):
        crew = crews[i % len(crews)]
        when = DAY + pd.Timedelta(days=int(rng.integers(300)))
        events.append((f"e{i}", when, when, None, ["Brno", "Praha"][i % 2]))
        for person in rng.choice(crew, size=2, replace=False):
            parts.append((f"e{i}", str(person), int(Role.SUSPECT), when))
        parts.append((f"e{i}", f"v{i}", int(Role.VICTIM), when))
    for crew in crews:
        for a, b in itertools.combinations(crew, 2):
            if rng.random() < 0.7:
                assoc.append((a, b, 3, 3, DAY))
    assoc += [(f"v{i}", f"v{i + 1}", 1, 3, DAY) for i in range(0, 20, 2)]  # unconnected pairs
    return Dataset(
        "crews",
        pd.DataFrame(events, columns=["event_id", "occurred_at", "created_at", "location_id", "city"]),
        pd.DataFrame(parts, columns=["event_id", "person_id", "role", "created_at"]),
        pd.DataFrame(assoc, columns=["person_a", "person_b", "type", "confidence", "created_at"]),
        pd.DataFrame(columns=["from_event", "to_event", "created_at"]),
        truth,
    )


@pytest.mark.parametrize("reachable_only", [True, False])
def test_training_never_reads_the_ground_truth(reachable_only):
    data = _crews(_NoTruth())
    graphs = {v: build(data, v) for v in (Variant.ASSOC, Variant.CO_OFFEND)}
    offend = co_participation(data.participations, OFFENDER_ROLES)
    pool = candidates(graphs[Variant.ASSOC], offend) | candidates(graphs[Variant.CO_OFFEND], offend)
    pairs = sorted(pool)

    scores, model = fit_and_score(
        data, graphs, offend, co_participation(data.participations), pool, pairs, seed=1, reachable_only=reachable_only
    )

    assert len(scores) == len(pairs) and ((0 < scores) & (scores < 1)).all()
    # The ten victim pairs have no common neighbour: only the full model trains on them.
    recorded = len(data.associations)
    assert model.n_pos == (recorded - 10 if reachable_only else recorded)
