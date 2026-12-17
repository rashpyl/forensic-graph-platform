"""Pair features for the logistic regression.

For a pair (a, b), computed on the training data only:

* ``cn``, ``aa``, ``jaccard`` on G-assoc and on G-co-offend (suffix ``|G-…``);
* ``deg_min``, ``deg_max``: the smaller and the larger degree of the two, per graph;
* ``co_offend``: shared events where both are Suspect/Perpetrator;
* ``co_other``: other shared events (any roles, e.g. victim and suspect, officer);
* ``same_city``: the cities of their latest events are the same (0 if unknown);
* ``gap_days``: smallest time between an event of a and an event of b (by
  ``occurred_at``); :data:`NO_GAP_DAYS` if one of them has no event.

The features of a pair ignore the edge between a and b themselves: neighbours are
``N(a) \\ {b}`` and ``N(b) \\ {a}``. A recorded pair (a training positive) is an edge of
both graphs, a hidden pair (a test positive) is not; without this rule Jaccard and the
degrees would tell the classifier "this pair is recorded" and nothing about hidden pairs.
CN and AA do not change (a and b are never their own common neighbour).
"""

from __future__ import annotations

import math
from collections.abc import Mapping, Sequence

import networkx as nx
import numpy as np
import pandas as pd

from fgml.data.synthetic import Dataset
from fgml.graphs import Pair, Variant

GRAPHS = (Variant.ASSOC, Variant.CO_OFFEND)
NO_GAP_DAYS = 730.0
STRUCTURAL = ["cn", "aa", "jaccard", "deg_min", "deg_max"]
FEATURES = [f"{f}|{v}" for v in GRAPHS for f in STRUCTURAL] + ["co_offend", "co_other", "same_city", "gap_days"]


def structural(graph: nx.Graph, pairs: Sequence[Pair]) -> pd.DataFrame:
    """CN, AA, Jaccard and both degrees of every pair, without the a–b edge itself."""
    neighbours = {node: set(graph[node]) for node in graph}
    weight = {node: 1 / math.log(len(n)) for node, n in neighbours.items() if len(n) > 1}
    rows = np.empty((len(pairs), 5))
    for i, (a, b) in enumerate(pairs):
        na, nb = neighbours[a] - {b}, neighbours[b] - {a}
        common = na & nb
        union = len(na) + len(nb) - len(common)
        da, db = len(na), len(nb)
        rows[i] = (len(common), sum(weight[w] for w in common), len(common) / union if union else 0.0,
                   min(da, db), max(da, db))
    return pd.DataFrame(rows, columns=STRUCTURAL)


def _latest_city(train: Dataset) -> pd.Series:
    rows = train.participations[["event_id", "person_id"]].merge(train.events[["event_id", "occurred_at", "city"]])
    rows = rows.sort_values(["occurred_at", "event_id"], kind="mergesort")
    return rows.groupby("person_id")["city"].last()


def _min_gap_days(train: Dataset, pairs: Sequence[Pair]) -> np.ndarray:
    """Smallest |occurred_at(a's event) − occurred_at(b's event)| per pair, in days."""
    times = train.participations[["event_id", "person_id"]].drop_duplicates().merge(
        train.events[["event_id", "occurred_at"]]
    )
    times["t"] = (times["occurred_at"] - pd.Timestamp("2000-01-01", tz="UTC")) / pd.Timedelta(days=1)
    counts = times.groupby("person_id").size()

    frame = pd.DataFrame(pairs, columns=["a", "b"])
    frame["pair"] = np.arange(len(frame))
    # Walk the events of the person with fewer events, look up the nearest of the other.
    na = frame["a"].map(counts).fillna(0).to_numpy()
    nb = frame["b"].map(counts).fillna(0).to_numpy()
    swap = na > nb
    frame["walk"] = np.where(swap, frame["b"], frame["a"])
    frame["other"] = np.where(swap, frame["a"], frame["b"])

    left = frame[["pair", "walk", "other"]].merge(times[["person_id", "t"]], left_on="walk", right_on="person_id")
    left = left[["pair", "other", "t"]].sort_values("t", kind="mergesort")
    right = times[["person_id", "t"]].rename(columns={"person_id": "other", "t": "t_other"}).sort_values("t_other")
    nearest = pd.merge_asof(left, right, left_on="t", right_on="t_other", by="other", direction="nearest")
    gap = (nearest["t"] - nearest["t_other"]).abs().groupby(nearest["pair"]).min()
    return gap.reindex(frame["pair"]).fillna(NO_GAP_DAYS).to_numpy()


def pair_features(
    train: Dataset,
    graphs: Mapping[Variant, nx.Graph],
    offend: Mapping[Pair, int],
    co_any: Mapping[Pair, int],
    pairs: Sequence[Pair],
) -> pd.DataFrame:
    """One row per pair (in the given order), columns :data:`FEATURES`."""
    parts = [structural(graphs[v], pairs).add_suffix(f"|{v}") for v in GRAPHS]
    out = pd.concat(parts, axis=1)
    out["co_offend"] = [offend.get(p, 0) for p in pairs]
    out["co_other"] = np.array([co_any.get(p, 0) for p in pairs], float) - out["co_offend"]

    city = _latest_city(train)
    ca = city.reindex([a for a, _ in pairs]).to_numpy()
    cb = city.reindex([b for _, b in pairs]).to_numpy()
    out["same_city"] = (pd.notna(ca) & (ca == cb)).astype(float)
    out["gap_days"] = _min_gap_days(train, pairs)
    return out[FEATURES]
