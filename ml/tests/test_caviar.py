"""CAVIAR loader and the sliding-window split, on toy phases."""

from __future__ import annotations

import networkx as nx
import numpy as np
import pytest

from fgml import caviar_eval
from fgml.data import caviar


def _phase(*edges: tuple[int, int, int]) -> nx.Graph:
    graph = nx.Graph()
    graph.add_weighted_edges_from(edges, weight="calls")
    return graph


def test_read_phase_sums_both_directions_and_merges_duplicate_ids(tmp_path):
    path = tmp_path / "CAVIAR1.csv"
    # Actor 2 is listed twice (like actor 9 in phase 7); 3 → 3 is a diagonal cell.
    path.write_text(
        '\ufeff"",1,2,3,2\n'
        '1,0,4.0,0,1.0\n'
        '2,2.0,0,0,0\n'
        '3,0,0,7.0,0\n'
        '2,0,0,5.0,0\n',
        encoding="utf-8",
    )
    graph = caviar.read_phase(path)
    assert sorted(graph.edges(data="calls")) == [(1, 2, 7), (2, 3, 5)]


# Phases 1..3 of a toy network: a star around 1, then 2–3 talk, then 4 joins.
PHASES = [
    _phase((1, 2, 3), (1, 3, 1)),
    _phase((1, 2, 2), (2, 3, 1), (3, 5, 1)),
    _phase((2, 5, 1), (1, 3, 2), (3, 4, 1), (1, 5, 1)),
]


def test_window_positives_are_new_pairs_of_present_actors():
    w = caviar_eval.window(PHASES, 2)
    # 2–5 and 1–5 are new and both actors were present; 1–3 is already known;
    # 3–4 involves the newcomer 4.
    assert w.positives == {("t2:1", "t2:5"), ("t2:2", "t2:5")}
    assert w.invisible == 1
    assert all(not w.train.has_edge(*p) for p in w.positives)
    assert w.train["t2:1"]["t2:2"]["calls"] == 5


def test_hard_negatives_are_the_distance_two_pairs():
    w = caviar_eval.window(PHASES, 2)
    table, _ = caviar_eval.pair_table(w, seed=1)
    hard = set(zip(*(table.loc[table["kind"] == "hard", c] for c in ("person_a", "person_b"))))
    # Distance 2 in 1–2, 1–3, 2–3, 3–5: 1–5, 2–5 (positives) and nothing else.
    assert hard == set()
    positives = table[table["kind"] == "positive"]
    assert positives["cn|calls"].tolist() == [1.0, 1.0]
    # Degrees in phases 1..2: 1 → 2, 2 → 2, 3 → 3, 5 → 1.
    assert positives["pa|calls"].tolist() == [2, 2]
    assert positives["cand|calls"].all()


def test_lr_scores_do_not_depend_on_the_next_phase():
    """The classifier only sees phases 1..t: other positives, same scores."""
    if not caviar.DATA_DIR.is_dir():
        pytest.skip("CAVIAR files are not available")
    w = caviar_eval.window(caviar.load(), 5)
    empty = caviar_eval.Window(w.t, w.train, frozenset(), w.invisible)
    table, _ = caviar_eval.pair_table(w, seed=3)
    blind, _ = caviar_eval.pair_table(empty, seed=3)
    keys = ["person_a", "person_b"]
    table, blind = (t.drop_duplicates(keys)[[*keys, "lr"]] for t in (table, blind))
    merged = table.merge(blind, on=keys, suffixes=("", "_blind"))
    assert len(merged) == len(blind) == len(table)
    assert (merged["lr"] > 0).sum() > 100
    assert np.array_equal(merged["lr"], merged["lr_blind"])


def test_hidden_contacts_are_removed_from_the_graph():
    whole = caviar.union(PHASES)
    w = caviar_eval.hidden(PHASES, 0.5, seed=4)
    assert len(w.positives) == whole.number_of_edges() // 2
    assert w.train.number_of_edges() + len(w.positives) == whole.number_of_edges()
    assert set(w.train) == {f"t3:{n}" for n in whole}  # actors stay, also without contacts
    assert all(not w.train.has_edge(*p) for p in w.positives)
    assert w.positives == caviar_eval.hidden(PHASES, 0.5, seed=4).positives
    table, _ = caviar_eval.pair_table(w, seed=4)
    negatives = set(zip(*(table.loc[table["kind"] == "random", c] for c in ("person_a", "person_b"))))
    assert not negatives & w.positives
    assert all(not whole.has_edge(int(a[3:]), int(b[3:])) for a, b in negatives)
