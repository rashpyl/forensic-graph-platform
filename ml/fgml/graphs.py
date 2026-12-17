"""Graphs of persons built from a dataset (the variants G-assoc, G-co, G-co-offend).

"Knowing each other" is not the same as "being in one event": a victim and a suspect,
or an officer and everyone they met, share events without any association. Which
person-to-person edges the graph contains therefore matters for every method that
counts neighbours:

* ``G-assoc``: recorded associations only;
* ``G-co``: recorded associations plus co-participation in an event, in any role;
* ``G-co-offend``: recorded associations plus co-participation where both persons are
  Suspect or Perpetrator.

Every person of the dataset is a node, also without edges (degree 0), so that all
variants share the same set of persons. Common neighbours and Adamic–Adar are counted
on the unweighted graph; the number of shared events is kept as an edge attribute.
"""

from __future__ import annotations

from collections import Counter
from collections.abc import Iterable
from enum import StrEnum
from itertools import combinations

import networkx as nx
import pandas as pd

from fgml.data.synthetic import OFFENDER_ROLES, Dataset, pair

Pair = tuple[str, str]


class Variant(StrEnum):
    ASSOC = "G-assoc"
    CO = "G-co"
    CO_OFFEND = "G-co-offend"


def co_participation(participations: pd.DataFrame, roles: Iterable[int] | None = None) -> Counter[Pair]:
    """Number of shared events per pair of persons.

    With ``roles``, an event counts only if both persons have one of these roles in it.
    A person with several roles in one event counts once.
    """
    rows = participations
    if roles is not None:
        rows = rows[rows["role"].isin(set(roles))]
    counts: Counter[Pair] = Counter()
    for persons in rows.groupby("event_id")["person_id"].unique():
        for a, b in combinations(sorted(persons), 2):
            counts[(a, b)] += 1
    return counts


def build(dataset: Dataset, variant: Variant) -> nx.Graph:
    """The person graph of one variant.

    Edge attributes: ``recorded`` (a recorded association) and ``events`` (number of
    shared events counted for this variant, 0 for G-assoc).
    """
    graph = nx.Graph(variant=str(variant))
    graph.add_nodes_from(sorted(dataset.persons))
    for a, b in dataset.association_pairs():
        graph.add_edge(a, b, recorded=True, events=0)

    if variant is not Variant.ASSOC:
        roles = OFFENDER_ROLES if variant is Variant.CO_OFFEND else None
        for (a, b), events in co_participation(dataset.participations, roles).items():
            if graph.has_edge(a, b):
                graph[a][b]["events"] = events
            else:
                graph.add_edge(a, b, recorded=False, events=events)
    return graph


def recorded_pairs(graph: nx.Graph) -> set[Pair]:
    return {pair(a, b) for a, b, recorded in graph.edges(data="recorded") if recorded}
