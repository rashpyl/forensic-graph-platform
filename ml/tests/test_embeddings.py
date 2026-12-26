import networkx as nx
import numpy as np
import pytest

from fgml.embeddings import Node2VecParams, embed, held_out, transition_weights, walks


def _graph():
    # t – v, t – x1 (x1 is also a neighbour of v), v – x2 (not a neighbour of t)
    return nx.Graph([("t", "v"), ("t", "x1"), ("v", "x1"), ("v", "x2")])


@pytest.mark.parametrize("p, q", [(1, 1), (0.25, 4), (4, 0.25)])
def test_transition_weights_follow_node2vec(p, q):
    options, weights = transition_weights(_graph(), "t", "v", p, q)

    by_node = dict(zip(options, weights))
    assert by_node["t"] == pytest.approx(1 / p)  # back to the previous node
    assert by_node["x1"] == pytest.approx(1.0)  # neighbour of the previous node
    assert by_node["x2"] == pytest.approx(1 / q)  # moving away


def test_low_p_returns_more_often():
    graph = nx.path_graph(["a", "b", "c", "d", "e"])

    def returns(p):
        params = Node2VecParams(walk_length=20, walks_per_node=50, p=p, q=1)
        count = 0
        for walk in walks(graph, params, seed=1):
            count += sum(walk[i] == walk[i - 2] for i in range(2, len(walk)))
        return count

    assert returns(0.25) > returns(4)


def test_walks_and_vectors_are_reproducible():
    graph = nx.karate_club_graph()
    graph = nx.relabel_nodes(graph, {n: f"n{n}" for n in graph})
    params = Node2VecParams(dimensions=8, walk_length=10, walks_per_node=3, epochs=2)

    assert walks(graph, params, seed=7) == walks(graph, params, seed=7)
    first, second = embed(graph, params, seed=7), embed(graph, params, seed=7)
    assert first.keys() == second.keys()
    assert all(np.array_equal(first[n], second[n]) for n in first)


def test_held_out_splits_positives_in_two():
    pairs = [(f"a{i}", f"b{i}") for i in range(200)]
    kept, out = held_out(pairs)

    assert sorted(kept + out) == sorted(pairs)
    assert not set(kept) & set(out)
    assert 70 < len(out) < 130
