"""Metrics: ROC-AUC, average precision, precision@k / recall@k per person, bootstrap.

ROC-AUC and AP are written out (and checked against scikit-learn in the tests) so that
the bootstrap can reuse the sorted negatives:

* ROC-AUC = mean over positives of the share of negatives scored lower (ties count ½);
* AP = mean over positives of the precision at that positive's score, where precision
  at ``s`` = positives ≥ s / all ≥ s (scikit-learn's step-wise AP, ties included).

**Ranking per person** (as in the interface): for each person with a positive, their
candidate pairs with a score > 0 are sorted by score (ties broken by a fixed random key)
and the top k are "suggested". precision@k = hits / k, recall@k = hits / the person's
positives (positives outside the candidates can never be hit). MRR = 1 / rank of the
first correct suggestion (0 if none). Means over persons.

**Intervals**: 95 % percentile bootstrap, 1000 resamples with a fixed seed.

* Per-person metrics resample persons.
* ROC-AUC and AP use a stratified bootstrap: every resample draws ``n_pos`` positives
  and ``n_neg`` negatives with replacement, each class separately. Both metrics depend
  on the negatives only through how many lie below / at each positive score, so the
  negatives are counted in the 2K + 1 intervals cut by the K distinct positive scores
  and resampled as a multinomial over those intervals — the same distribution as
  resampling 10⁶ negatives one by one, at a fraction of the cost.
"""

from __future__ import annotations

from collections.abc import Sequence

import numpy as np
import pandas as pd

KS = (1, 3, 5, 10)
N_BOOT = 1000


def _ranks(pos: np.ndarray, neg_sorted: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Per positive: negatives scored lower (ties ½), negatives scored ≥."""
    below = np.searchsorted(neg_sorted, pos, side="left")
    equal = np.searchsorted(neg_sorted, pos, side="right") - below
    return below + 0.5 * equal, len(neg_sorted) - below


def _average_precision(pos: np.ndarray, neg_at_least: np.ndarray) -> float:
    pos_sorted = np.sort(pos)
    pos_at_least = len(pos) - np.searchsorted(pos_sorted, pos, side="left")
    return float(np.mean(pos_at_least / (pos_at_least + neg_at_least)))


def roc_auc(pos: Sequence[float], neg: Sequence[float]) -> float:
    pos, neg = np.asarray(pos, float), np.sort(np.asarray(neg, float))
    lower, _ = _ranks(pos, neg)
    return float(np.mean(lower / len(neg)))


def average_precision(pos: Sequence[float], neg: Sequence[float]) -> float:
    pos, neg = np.asarray(pos, float), np.sort(np.asarray(neg, float))
    _, at_least = _ranks(pos, neg)
    return _average_precision(pos, at_least)


def ci(samples: np.ndarray) -> tuple[float, float]:
    lo, hi = np.percentile(samples, [2.5, 97.5])
    return float(lo), float(hi)


def pair_metrics(pos: Sequence[float], neg: Sequence[float], n_boot: int = N_BOOT, seed: int = 0) -> dict[str, float]:
    """ROC-AUC and AP with stratified bootstrap intervals (positives and negatives)."""
    pos, neg = np.asarray(pos, float), np.sort(np.asarray(neg, float))
    lower, at_least = _ranks(pos, neg)
    out = {"roc_auc": float(np.mean(lower / len(neg))), "ap": _average_precision(pos, at_least)}

    levels, level_of = np.unique(pos, return_inverse=True)
    # Negatives per interval: < levels[0], == levels[0], (levels[0], levels[1]), == levels[1], …, > levels[-1].
    edges = np.empty(2 * len(levels), int)
    edges[0::2] = np.searchsorted(neg, levels, side="left")
    edges[1::2] = np.searchsorted(neg, levels, side="right")
    counts = np.diff(np.concatenate([[0], edges, [len(neg)]]))

    rng = np.random.default_rng(seed)
    pos_idx = rng.integers(len(pos), size=(n_boot, len(pos)))
    neg_counts = rng.multinomial(len(neg), counts / len(neg), size=n_boot)
    cumulative = np.cumsum(neg_counts, axis=1)
    below = cumulative[:, 0:-1:2] if len(levels) else cumulative[:, :0]
    equal = neg_counts[:, 1::2]
    aucs = np.empty(n_boot)
    aps = np.empty(n_boot)
    for b in range(n_boot):
        j = level_of[pos_idx[b]]
        aucs[b] = np.mean((below[b, j] + 0.5 * equal[b, j]) / len(neg))
        aps[b] = _average_precision(pos[pos_idx[b]], len(neg) - below[b, j])
    out["roc_auc_lo"], out["roc_auc_hi"] = ci(aucs)
    out["ap_lo"], out["ap_hi"] = ci(aps)
    return out


def per_person(rows: pd.DataFrame, ks: Sequence[int] = KS) -> pd.DataFrame:
    """MRR, precision@k and recall@k for every person with a positive.

    ``rows``: person_a, person_b, label (bool), score, key (tie-break). One row per
    pair; each pair is ranked in the lists of both its persons.
    """
    both = pd.concat(
        [
            rows[["person_a", "person_b", "label", "score", "key"]].rename(columns={"person_a": "person", "person_b": "other"}),
            rows[["person_b", "person_a", "label", "score", "key"]].rename(columns={"person_b": "person", "person_a": "other"}),
        ],
        ignore_index=True,
    )
    positives = both[both["label"]].groupby("person").size()
    ranked = both[both["person"].isin(positives.index) & (both["score"] > 0)]
    ranked = ranked.sort_values(["person", "score", "key"], ascending=[True, False, True], kind="mergesort")
    rank = ranked.groupby("person").cumcount()
    out = pd.DataFrame(index=positives.index.sort_values())
    first_hit = rank[ranked["label"]].groupby(ranked["person"][ranked["label"]]).min()
    out["mrr"] = (1.0 / (first_hit + 1)).reindex(out.index, fill_value=0.0)
    for k in ks:
        hits = ranked["label"][rank < k].groupby(ranked["person"][rank < k]).sum()
        hits = hits.reindex(out.index, fill_value=0)
        out[f"p@{k}"] = hits / k
        out[f"r@{k}"] = hits / positives.reindex(out.index)
    return out


def person_metrics(table: pd.DataFrame, n_boot: int = N_BOOT, seed: int = 0) -> dict[str, float]:
    """Means of :func:`per_person` with bootstrap intervals over persons."""
    values = table.to_numpy(float)
    rng = np.random.default_rng(seed)
    idx = rng.integers(len(values), size=(n_boot, len(values)))
    boot = values[idx].mean(axis=1)
    out: dict[str, float] = {"persons": len(values)}
    for j, column in enumerate(table.columns):
        out[column] = float(values[:, j].mean())
        out[f"{column}_lo"], out[f"{column}_hi"] = ci(boot[:, j])
    return out
