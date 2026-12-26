"""Candidate pairs: the only pairs that are scored.

Scoring all pairs of persons is impossible (tens of millions on 10k events). A pair is
a candidate if it is not recorded yet and

* the two persons are within distance 2 in the graph (a common neighbour, or an
  unrecorded edge such as co-participation in G-co), or
* they took part in one event as Suspect/Perpetrator.

The share of test positives among the candidates (:func:`coverage`) is an upper bound
of the recall of every method. The application will use the same rule.
"""

from __future__ import annotations

from collections.abc import Iterable
from itertools import combinations

import networkx as nx

from fgml.data.synthetic import pair
from fgml.graphs import Pair, recorded_pairs


def candidates(graph: nx.Graph, offender_co: Iterable[Pair] = ()) -> set[Pair]:
    found: set[Pair] = set()
    for node in graph:
        found.update(combinations(sorted(graph[node]), 2))
    found.update(pair(a, b) for a, b, recorded in graph.edges(data="recorded") if not recorded)
    found.update(pair(a, b) for a, b in offender_co)
    return found - recorded_pairs(graph)


def coverage(found: set[Pair], positives: Iterable[Pair]) -> float:
    """Share of ``positives`` among the candidates (NaN without positives)."""
    positives = set(positives)
    return len(positives & found) / len(positives) if positives else float("nan")
