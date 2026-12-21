"""CAVIAR: the phone-call network of a Montreal drug-trafficking investigation.

Morselli, C. (2009). *Inside Criminal Networks*. Springer, Appendix pp. 173–186. Files
from the UCINET "Covert Networks" collection (see ``ml/README.md``), not committed.

Eleven phases of about two months; ``CAVIAR{i}.csv`` is a directed matrix of the calls
intercepted in phase ``i`` (row → column). The phases are the source of truth; the full
matrix ``CAVIAR_FULL.csv`` does not equal their sum and is not used.

Each phase becomes an undirected graph: an edge where at least one call was made in
either direction, ``calls`` = calls in both directions. An actor is *present* in a phase
if they have a call in it (every actor listed in a phase has one).

Data quirk: phase 7 lists actor 9 twice. The second copy only receives one call from
actor 3, who also calls the first copy; the copies are merged (3–9 gets 13 calls instead
of 12, the unweighted graph does not change).
"""

from __future__ import annotations

import csv
from functools import reduce
from pathlib import Path

import networkx as nx

from fgml.data.synthetic import REPO_ROOT

DATA_DIR = REPO_ROOT / "data" / "caviar" / "Caviar CSV_v2"
PHASES = 11


def read_phase(path: Path) -> nx.Graph:
    with open(path, encoding="utf-8-sig", newline="") as f:
        rows = list(csv.reader(f))
    ids = [int(x) for x in rows[0][1:]]
    graph = nx.Graph()
    for row in rows[1:]:
        source = int(row[0])
        for target, value in zip(ids, row[1:]):
            calls = int(float(value))
            if calls == 0 or source == target:
                continue
            if graph.has_edge(source, target):
                graph[source][target]["calls"] += calls
            else:
                graph.add_edge(source, target, calls=calls)
    return graph


def load(data_dir: Path = DATA_DIR) -> list[nx.Graph]:
    """The 11 phase graphs, phase 1 first."""
    return [read_phase(data_dir / f"CAVIAR{i}.csv") for i in range(1, PHASES + 1)]


def union(phases: list[nx.Graph]) -> nx.Graph:
    """Phases merged into one graph; ``calls`` are summed."""

    def add(acc: nx.Graph, phase: nx.Graph) -> nx.Graph:
        for a, b, calls in phase.edges(data="calls"):
            if acc.has_edge(a, b):
                acc[a][b]["calls"] += calls
            else:
                acc.add_edge(a, b, calls=calls)
        return acc

    return reduce(add, phases, nx.Graph())


if __name__ == "__main__":
    for i, g in enumerate(load(), start=1):
        print(f"phase {i}: {g.number_of_nodes()} actors, {g.number_of_edges()} pairs, "
              f"{g.size(weight='calls')} calls")
