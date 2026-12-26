"""Structural statistics of a person graph, to compare the synthetic data with CAVIAR.

Only nodes with at least one edge are counted: the synthetic graphs contain every
person of the dataset, most of them without any person-to-person edge, while CAVIAR
lists only people who took part in intercepted calls. Density depends strongly on the
number of nodes (about 110 in CAVIAR, thousands in the synthetic data), so the
comparison relies on clustering and on the degree distribution.
"""

from __future__ import annotations

import statistics

import networkx as nx


def describe(graph: nx.Graph) -> dict[str, float]:
    """Size, degrees, clustering and connectivity of the non-isolated part of ``graph``."""
    core = graph.subgraph([n for n, d in graph.degree() if d > 0])
    n = core.number_of_nodes()
    if n == 0:
        return {"nodes": 0, "edges": 0}
    degrees = [d for _, d in core.degree()]
    largest = max(nx.connected_components(core), key=len)
    return {
        "nodes": n,
        "edges": core.number_of_edges(),
        "density": nx.density(core),
        "mean_degree": statistics.fmean(degrees),
        "median_degree": statistics.median(degrees),
        "max_degree": max(degrees),
        # Average of the local clustering coefficients: how often two contacts of a
        # person are in contact with each other.
        "avg_clustering": nx.average_clustering(core),
        # Global clustering: share of closed triangles among connected triples.
        "transitivity": nx.transitivity(core),
        "components": nx.number_connected_components(core),
        "largest_component_share": len(largest) / n,
    }
