"""Logistic regression on pair features (:mod:`fgml.features`).

**Training** uses only what the analyst has, never the ground truth:

* positives: the recorded associations of the training data that would be candidates if
  they were not recorded — a common neighbour in G-assoc or G-co-offend (without the
  pair's own edge) or a shared event as offenders. The rule is purely structural, it
  reads the training graph only. The model only ever ranks candidates; a recorded
  association between two otherwise unconnected persons (family, school friends, …)
  teaches it nothing about candidates and, kept in, makes "few contacts, far apart in
  time" look like a sign of an association. ``reachable_only=False`` keeps all recorded
  associations (the report's negative result "LR (all recorded)");
* negatives: :data:`NEGATIVES_PER_POSITIVE` × as many pairs drawn at random from the
  candidates of G-assoc and G-co-offend (pairs at distance 2 or seen together as
  offenders) that have no recorded association. Hidden associations can be drawn as
  negatives, as they would be in real use.

**Cross-fitting.** The candidate pool is small (on 10k about 11 000 pairs, fewer than
10 × the recorded associations), so the negatives drawn for training are nearly all
candidates — including the pairs that are evaluated. To never score a pair with a model
that saw it, every pair goes to one of :data:`FOLDS` folds by a stable hash (CRC-32 of
its ids); the pairs of fold k are scored by a model trained on all recorded associations
and on negatives from the other folds only. The reported coefficients come from one
model trained on all folds. Count features are put through
``log1p`` and every feature is standardised, so the coefficients are comparable:
a coefficient is the change of the log-odds for one standard deviation of the feature.
"""

from __future__ import annotations

import zlib
from collections.abc import Callable, Iterable, Mapping, Sequence
from dataclasses import dataclass

import networkx as nx
import numpy as np
import pandas as pd
from sklearn.linear_model import LogisticRegression
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import FunctionTransformer, StandardScaler

from fgml.data.synthetic import Dataset
from fgml.features import FEATURES, pair_features
from fgml.graphs import Pair, Variant

NEGATIVES_PER_POSITIVE = 10
FOLDS = 5
LOG_FEATURES = [f for f in FEATURES if not f.startswith("jaccard") and f != "same_city"]


def _log_counts(frame: pd.DataFrame, columns: Sequence[str]) -> pd.DataFrame:
    out = frame.copy()
    out[list(columns)] = np.log1p(out[list(columns)])
    return out


@dataclass
class PairClassifier:
    model: object
    columns: list[str]
    n_pos: int
    n_neg: int

    def score(self, features: pd.DataFrame) -> np.ndarray:
        return self.model.predict_proba(features[self.columns])[:, 1]

    def coefficients(self) -> pd.Series:
        return pd.Series(self.model[-1].coef_[0], index=self.columns)


def fit(
    features: pd.DataFrame,
    labels: np.ndarray,
    columns: Sequence[str] = FEATURES,
    log_columns: Sequence[str] = LOG_FEATURES,
) -> PairClassifier:
    """``log1p`` of ``log_columns``, standardisation, logistic regression."""
    model = make_pipeline(
        FunctionTransformer(_log_counts, kw_args={"columns": list(log_columns)}),
        StandardScaler(),
        LogisticRegression(alpha=1.0, max_iter=2000),
    )
    model.fit(features[list(columns)], labels)
    return PairClassifier(model, list(columns), int(labels.sum()), int((~labels).sum()))


def training_pairs(recorded: Iterable[Pair], pool: Iterable[Pair], seed: int) -> tuple[list[Pair], np.ndarray]:
    """Recorded pairs (label True) and a seeded sample of ``pool`` (label False)."""
    positives = sorted(recorded)
    pool = sorted(set(pool) - set(positives))
    n = min(len(pool), NEGATIVES_PER_POSITIVE * len(positives))
    chosen = np.random.default_rng(seed).choice(len(pool), size=n, replace=False)
    negatives = [pool[i] for i in sorted(chosen)]
    return positives + negatives, np.r_[np.ones(len(positives), bool), np.zeros(n, bool)]


def fold_of(pairs: Iterable[Pair]) -> np.ndarray:
    return np.array([zlib.crc32(f"{a}|{b}".encode()) % FOLDS for a, b in pairs])


def fit_and_score(
    train: Dataset,
    graphs: Mapping[Variant, nx.Graph],
    offend: Mapping[Pair, int],
    co_any: Mapping[Pair, int],
    pool: Iterable[Pair],
    pairs: list[Pair],
    seed: int = 0,
    reachable_only: bool = True,
) -> tuple[np.ndarray, PairClassifier]:
    """Cross-fitted probabilities of ``pairs`` and the model trained on all folds.

    Uses the training data (events, participations, recorded associations) and never
    its ground truth.
    """
    recorded = reachable_recorded(train, graphs, offend, co_any) if reachable_only else sorted(train.association_pairs())
    return cross_fit(recorded, pool, pairs, lambda ps: pair_features(train, graphs, offend, co_any, ps), seed)


def reachable_recorded(
    train: Dataset, graphs: Mapping[Variant, nx.Graph], offend: Mapping[Pair, int], co_any: Mapping[Pair, int]
) -> list[Pair]:
    """Recorded associations that would be candidates if they were not recorded (module text)."""
    recorded = sorted(train.association_pairs())
    x = pair_features(train, graphs, offend, co_any, recorded)
    reachable = (x["cn|G-assoc"] > 0) | (x["cn|G-co-offend"] > 0) | (x["co_offend"] > 0)
    return [p for p, keep in zip(recorded, reachable) if keep]


def cross_fit(
    positives: Iterable[Pair],
    pool: Iterable[Pair],
    pairs: list[Pair],
    featurize: Callable[[list[Pair]], pd.DataFrame],
    seed: int = 0,
    columns: Sequence[str] = FEATURES,
    log_columns: Sequence[str] = LOG_FEATURES,
) -> tuple[np.ndarray, PairClassifier]:
    """Cross-fitted probabilities of ``pairs`` (see the module text) and the full model."""
    train_pairs, labels = training_pairs(positives, pool, seed)
    train_x = featurize(train_pairs)
    train_fold = fold_of(train_pairs)
    x = featurize(pairs)
    fold = fold_of(pairs)

    scores = np.empty(len(pairs))
    for k in range(FOLDS):
        keep = labels | (train_fold != k)
        if (fold == k).any():
            scores[fold == k] = fit(train_x[keep], labels[keep], columns, log_columns).score(x[fold == k])
    return scores, fit(train_x, labels, columns, log_columns)
