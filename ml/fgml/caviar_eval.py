"""Future links on CAVIAR: a sliding window over the phases.

Window ``t`` (t = 3..10): the methods see the union of phases 1..t (who called whom and
how often). Positives are the pairs that talk for the first time in phase t+1, both
actors already present in 1..t (pairs with a newcomer are counted in ``invisible``).
Pairs first linked later (t+2, …) are negatives of window t: the task is "next phase".

Negatives, as on the synthetic data:

* ``hard``: candidates, i.e. non-linked pairs at distance 2 (a common contact);
* ``random``: all non-linked pairs of present actors (the windows are small, so no
  sampling is needed; the hard pairs are among them).

Methods: CN, AA, Jaccard and Preferential Attachment (``deg(a) · deg(b)``, only on the
candidates) on the unweighted call graph (suffix ``|calls``) and a reduced
logistic regression. CAVIAR has no roles, places, cities or event times, so the
regression only has structural features (:data:`FEATURES`) and, for ``lr``, the call
counts (:data:`CALL_FEATURES`); ``lr_nocalls`` leaves them out. As on the synthetic
data, the training positives are the known links that would themselves be candidates
(a common contact once the link is removed), the negatives are the candidates, the
scores are cross-fitted (:func:`fgml.classifier.cross_fit`) and only candidates are
re-ranked. Co-occurrence does not exist here.

Actor ids are prefixed with the window (``t3:12``): an actor of two windows counts as
two persons, so the windows can be evaluated together (one pooled row) like the seeds of
the synthetic data.

:func:`hidden` is the second task on the same data, hidden contacts: a random share of the
edges of all phases together is removed and has to be found again. It returns the same
:class:`Window`, so the methods, features and training are exactly those above.
"""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass, field
from itertools import combinations

import networkx as nx
import numpy as np
import pandas as pd

from fgml import embeddings
from fgml.candidates import candidates
from fgml.classifier import PairClassifier, cross_fit
from fgml.data.caviar import union
from fgml.data.synthetic import pair
from fgml.evaluation import N2V_PARAMS
from fgml.features import STRUCTURAL, structural
from fgml.graphs import Pair

WINDOWS = range(3, 11)
VARIANT = "calls"
CALL_FEATURES = ["strength_min", "strength_max", "wcn"]
FEATURES = STRUCTURAL + CALL_FEATURES
LOG_FEATURES = [f for f in FEATURES if f != "jaccard"]
MODELS = {"lr": FEATURES, "lr_nocalls": STRUCTURAL}


@dataclass(frozen=True)
class Window:
    """One window; ``groups`` makes it usable by :func:`fgml.evaluation.evaluate`."""

    t: int
    train: nx.Graph
    positives: frozenset[Pair]
    invisible: int
    groups: dict[str, frozenset[Pair]] = field(default_factory=dict)

    def __post_init__(self) -> None:
        leaked = [p for p in self.positives if self.train.has_edge(*p)]
        if leaked:
            raise ValueError(f"{len(leaked)} test positives are edges of the training graph")
        self.groups.setdefault("all", self.positives)


def _relabel(graph: nx.Graph, t: int) -> nx.Graph:
    return nx.relabel_nodes(graph, {node: f"t{t}:{node}" for node in graph})


def window(phases: Sequence[nx.Graph], t: int) -> Window:
    """Train on phases 1..t, positives = pairs first linked in phase t+1."""
    train = _relabel(union(phases[:t]), t)
    nx.set_edge_attributes(train, True, "recorded")  # known links, not candidates
    following = _relabel(phases[t], t)
    new = {pair(a, b) for a, b in following.edges if not train.has_edge(a, b)}
    visible = frozenset(p for p in new if p[0] in train and p[1] in train)
    return Window(t, train, visible, len(new) - len(visible))


def windows(phases: Sequence[nx.Graph], ts: Sequence[int] = WINDOWS) -> list[Window]:
    return [window(phases, t) for t in ts]


def hidden(phases: Sequence[nx.Graph], share: float, seed: int) -> Window:
    """All phases together without a random ``share`` of the contacts, which are the positives."""
    train = _relabel(union(phases), len(phases))
    nx.set_edge_attributes(train, True, "recorded")
    edges = sorted(pair(a, b) for a, b in train.edges)
    chosen = np.random.default_rng(seed).choice(len(edges), int(share * len(edges)), replace=False)
    removed = frozenset(edges[i] for i in chosen)
    train.remove_edges_from(removed)
    return Window(len(phases), train, removed, 0)


def features(graph: nx.Graph, pairs: Sequence[Pair]) -> pd.DataFrame:
    """Structural features plus call counts, without the a–b edge itself.

    ``strength_*``: calls of each actor with everybody else; ``wcn``: weighted common
    neighbours, Σ over common contacts w of min(calls(a, w), calls(b, w)).
    """
    out = structural(graph, pairs)
    strength = dict(graph.degree(weight="calls"))
    rows = np.empty((len(pairs), 3))
    for i, (a, b) in enumerate(pairs):
        own = graph[a][b]["calls"] if graph.has_edge(a, b) else 0
        sa, sb = strength[a] - own, strength[b] - own
        common = (set(graph[a]) & set(graph[b])) - {a, b}
        rows[i] = (min(sa, sb), max(sa, sb), sum(min(graph[a][w]["calls"], graph[b][w]["calls"]) for w in common))
    out[CALL_FEATURES] = rows
    return out


def pair_table(w: Window, seed: int = 0) -> tuple[pd.DataFrame, dict[str, PairClassifier]]:
    """Pairs of one window with kind, scores and cross-fitted LR probabilities."""
    graph = w.train
    found = candidates(graph)
    hard = found - w.positives
    random = {pair(a, b) for a, b in combinations(graph, 2) if not graph.has_edge(a, b)} - w.positives
    kinds = [("positive", w.positives), ("hard", hard), ("random", random)]
    table = pd.DataFrame(
        [(a, b, kind) for kind, pairs in kinds for a, b in sorted(pairs)],
        columns=["person_a", "person_b", "kind"],
    )
    table["key"] = np.random.default_rng(seed).random(len(table))
    pairs = list(zip(table["person_a"], table["person_b"]))
    x = features(graph, pairs)
    for name in ("cn", "aa", "jaccard"):
        table[f"{name}|{VARIANT}"] = x[name].to_numpy()
    inside = np.array([p in found for p in pairs])
    table[f"cand|{VARIANT}"] = inside
    degree = dict(graph.degree())
    table[f"pa|{VARIANT}"] = np.where(inside, [degree[a] * degree[b] for a, b in pairs], 0)

    known = [pair(a, b) for a, b in graph.edges]
    reachable = features(graph, known)["cn"].to_numpy() > 0
    positives = [p for p, keep in zip(known, reachable) if keep]
    ranked = [p for p, keep in zip(pairs, inside) if keep]
    models: dict[str, PairClassifier] = {}
    for column, columns in MODELS.items():
        logs = [c for c in LOG_FEATURES if c in columns]
        scores, models[column] = cross_fit(positives, found, ranked, lambda ps: features(graph, ps), seed, columns, logs)
        table[f"cand|{column}"] = inside
        table[column] = 0.0
        table.loc[inside, column] = scores
    scores, models["n2v"] = embeddings.fit_and_score(graph, positives, found, ranked, N2V_PARAMS, seed)
    table["cand|n2v"] = inside
    table["n2v"] = 0.0
    table.loc[inside, "n2v"] = scores
    return table, models


def stats(w: Window, table: pd.DataFrame) -> dict[str, float]:
    """Size of a window, for the report."""
    pos = table[table["kind"] == "positive"]
    return {
        "t": w.t,
        "actors": w.train.number_of_nodes(),
        "edges": w.train.number_of_edges(),
        "positives": len(w.positives),
        "invisible": w.invisible,
        "hard": int((table["kind"] == "hard").sum()),
        "random": int((table["kind"] == "random").sum()),
        "coverage": float(pos[f"cand|{VARIANT}"].mean()) if len(pos) else float("nan"),
    }
