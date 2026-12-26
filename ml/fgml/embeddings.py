"""Node2Vec embeddings and a logistic regression on them, for comparison only.

Node2Vec (Grover & Leskovec 2016) learns a vector per node from biased second-order
random walks. A walk that has just moved from ``t`` to ``v`` chooses the next node ``x``
among the neighbours of ``v`` with weight

* ``1 / p`` if ``x == t`` (going back),
* ``1`` if ``x`` is a neighbour of ``t`` (staying close, like breadth-first search),
* ``1 / q`` otherwise (moving away, like depth-first search),

see :func:`transition_weights`. The walks are fed to skip-gram (gensim ``Word2Vec``).
A pair is described by the element-wise (Hadamard) product of its two vectors, which
the original evaluation found best on average, and scored by a logistic regression.

**Protocol.** Following the original evaluation, the recorded associations used as
training positives must not be edges of the graph the embeddings are learned on,
otherwise the classifier learns "these two are joined by an edge", which never holds
for a hidden pair. The training positives are therefore split in two by a stable hash:
one half stays in the graph, the other half is removed from it and becomes the
classifier's positives. An edge that also stands for a shared event (``events > 0`` in
G-co-offend) is kept, because a hidden pair that offended together has that edge too.
Negatives, cross-fitting and the candidate restriction are those of
:mod:`fgml.classifier`.

**Reproducibility.** Walks use a seeded NumPy generator over nodes in sorted order;
Word2Vec runs on one thread with a fixed seed and a hash function that does not depend
on Python's per-process string hashing, so two runs give the same vectors.
"""

from __future__ import annotations

import zlib
from collections.abc import Iterable, Sequence
from dataclasses import dataclass

import networkx as nx
import numpy as np
import pandas as pd
from gensim.models import Word2Vec

from fgml.classifier import PairClassifier, cross_fit
from fgml.graphs import Pair


@dataclass(frozen=True)
class Node2VecParams:
    dimensions: int = 64
    walk_length: int = 30
    walks_per_node: int = 10
    window: int = 5
    p: float = 1.0
    q: float = 1.0
    epochs: int = 5


def transition_weights(graph: nx.Graph, previous: str, current: str, p: float, q: float) -> tuple[list[str], np.ndarray]:
    """Unnormalised probabilities of the next step after ``previous`` → ``current``."""
    neighbours = sorted(graph[current])
    back = set(graph[previous])
    weights = np.array([1 / p if x == previous else 1.0 if x in back else 1 / q for x in neighbours])
    return neighbours, weights


def walks(graph: nx.Graph, params: Node2VecParams, seed: int) -> list[list[str]]:
    """``walks_per_node`` walks from every node with at least one edge."""
    rng = np.random.default_rng(seed)
    nodes = sorted(n for n in graph if graph.degree(n) > 0)
    neighbours = {n: sorted(graph[n]) for n in nodes}
    cache: dict[tuple[str, str], tuple[list[str], np.ndarray]] = {}
    result = []
    for _ in range(params.walks_per_node):
        for start in rng.permutation(nodes):
            walk = [start, neighbours[start][rng.integers(len(neighbours[start]))]]
            while len(walk) < params.walk_length:
                key = (walk[-2], walk[-1])
                if key not in cache:
                    options, w = transition_weights(graph, *key, params.p, params.q)
                    cache[key] = (options, np.cumsum(w) / w.sum())
                options, cumulative = cache[key]
                walk.append(options[min(int(np.searchsorted(cumulative, rng.random(), side="right")), len(options) - 1)])
            result.append(walk)
    return result


def _stable_hash(text: str) -> int:
    return zlib.crc32(text.encode())


def embed(graph: nx.Graph, params: Node2VecParams = Node2VecParams(), seed: int = 0) -> dict[str, np.ndarray]:
    """A vector per node with at least one edge."""
    sentences = walks(graph, params, seed)
    if not sentences:
        return {}
    model = Word2Vec(
        sentences, vector_size=params.dimensions, window=params.window, min_count=0, sg=1,
        workers=1, seed=seed, epochs=params.epochs, hashfxn=_stable_hash,
    )
    return {node: model.wv[node] for node in model.wv.index_to_key}


def hadamard(vectors: dict[str, np.ndarray], pairs: Sequence[Pair], dimensions: int) -> pd.DataFrame:
    """Element-wise product of the two vectors; zeros for a node without a vector."""
    zero = np.zeros(dimensions)
    rows = np.array([vectors.get(a, zero) * vectors.get(b, zero) for a, b in pairs]).reshape(len(pairs), dimensions)
    return pd.DataFrame(rows, columns=columns(dimensions))


def columns(dimensions: int) -> list[str]:
    return [f"h{i}" for i in range(dimensions)]


def held_out(positives: Iterable[Pair]) -> tuple[list[Pair], list[Pair]]:
    """(kept in the graph, held out as classifier positives), split by a stable hash."""
    kept, out = [], []
    for a, b in sorted(positives):
        (out if zlib.crc32(f"n2v|{a}|{b}".encode()) % 2 else kept).append((a, b))
    return kept, out


def fit_and_score(
    graph: nx.Graph,
    positives: Iterable[Pair],
    pool: Iterable[Pair],
    pairs: list[Pair],
    params: Node2VecParams = Node2VecParams(),
    seed: int = 0,
) -> tuple[np.ndarray, PairClassifier | None]:
    """Cross-fitted Node2Vec + LR probabilities of ``pairs`` (protocol in the module text)."""
    _, out = held_out(positives)
    if not out:
        # Too few recorded associations to hold any out (only in toy graphs): no model.
        return np.zeros(len(pairs)), None
    residual = graph.copy()
    for a, b in out:
        if residual.has_edge(a, b) and not residual[a][b].get("events", 0):
            residual.remove_edge(a, b)
    vectors = embed(residual, params, seed)
    return cross_fit(
        out, pool, pairs, lambda ps: hadamard(vectors, ps, params.dimensions), seed,
        columns(params.dimensions), [],
    )
