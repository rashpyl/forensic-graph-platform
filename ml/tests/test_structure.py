import networkx as nx
import pytest

from fgml.structure import describe


def test_counts_only_nodes_with_edges():
    graph = nx.Graph()
    graph.add_nodes_from(["lonely-1", "lonely-2"])
    graph.add_edges_from([("a", "b"), ("b", "c"), ("c", "a"), ("c", "d")])

    stats = describe(graph)

    assert stats["nodes"] == 4
    assert stats["edges"] == 4
    assert stats["max_degree"] == 3
    assert stats["median_degree"] == 2
    assert stats["mean_degree"] == pytest.approx(2.0)
    assert stats["density"] == pytest.approx(4 / 6)
    # a and b: clustering 1, c: one closed pair of three, d: 0.
    assert stats["avg_clustering"] == pytest.approx((1 + 1 + 1 / 3 + 0) / 4)
    assert stats["transitivity"] == pytest.approx(3 * 1 / 5)
    assert stats["components"] == 1
    assert stats["largest_component_share"] == 1


def test_largest_component_share():
    graph = nx.Graph([("a", "b"), ("b", "c"), ("x", "y")])

    stats = describe(graph)

    assert stats["components"] == 2
    assert stats["largest_component_share"] == pytest.approx(3 / 5)


def test_empty_graph():
    assert describe(nx.Graph()) == {"nodes": 0, "edges": 0}
