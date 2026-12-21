"""Scores without training: co-occurrence, CN, Adamic–Adar, Jaccard, Preferential Attachment.

* **Co-occurrence**: shared events as Suspect/Perpetrator ("they were seen together").
* **Common Neighbours (CN)**: ``|N(a) ∩ N(b)|``.
* **Adamic–Adar (AA)**: ``Σ 1 / log deg(w)`` over common neighbours ``w``; a shared hub
  (an officer, a busy place) counts less than a shared little-known acquaintance.
* **Jaccard**: ``|N(a) ∩ N(b)| / |N(a) ∪ N(b)|`` (a feature of the classifier).
* **Preferential Attachment (PA)**: ``deg(a) · deg(b)``: new links tend to go to
  well-connected persons. It is positive for almost every pair, so the evaluation
  keeps it only on the candidates (like the other methods, which are 0 elsewhere).

Every common neighbour has degree ≥ 2, so ``log deg(w) > 0``. :func:`explain` lists the
common neighbours behind a score; this is what the analyst will see.
"""

from __future__ import annotations

import math
from collections.abc import Iterable, Mapping

import networkx as nx
import pandas as pd

from fgml.graphs import Pair

SCORE_COLUMNS = ["co_offend", "cn", "aa", "jaccard", "pa"]


def common_neighbours(graph: nx.Graph, a: str, b: str) -> set[str]:
    return set(graph[a]) & set(graph[b])


def adamic_adar_weight(graph: nx.Graph, node: str) -> float:
    return 1 / math.log(graph.degree(node))


def score(graph: nx.Graph, pairs: Iterable[Pair], offender_co: Mapping[Pair, int]) -> pd.DataFrame:
    """One row per pair (sorted): person_a, person_b, co_offend, cn, aa, jaccard, pa."""
    neighbours = {node: set(graph[node]) for node in graph}
    weight = {node: 1 / math.log(len(n)) for node, n in neighbours.items() if len(n) > 1}
    rows = []
    for a, b in sorted(pairs):
        na, nb = neighbours[a], neighbours[b]
        common = na & nb
        union = len(na | nb)
        rows.append(
            (
                a,
                b,
                offender_co.get((a, b), 0),
                len(common),
                sum(weight[w] for w in common),
                len(common) / union if union else 0.0,
                len(na) * len(nb),
            )
        )
    return pd.DataFrame(rows, columns=["person_a", "person_b", *SCORE_COLUMNS])


def explain(graph: nx.Graph, a: str, b: str, k: int = 5) -> list[tuple[str, float]]:
    """Top ``k`` common neighbours by their Adamic–Adar contribution (ties by id)."""
    contributions = [(w, adamic_adar_weight(graph, w)) for w in common_neighbours(graph, a, b)]
    return sorted(contributions, key=lambda item: (-item[1], item[0]))[:k]
