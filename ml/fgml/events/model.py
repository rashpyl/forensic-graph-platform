"""Logistic regression for event links, its training data and its explanations.

**Training uses only what an analyst has**, never the ground truth:

* positives: recorded event links that are candidates (:mod:`fgml.events.candidates`) —
  the model only ever ranks candidates, so a link between two events that would never be
  compared teaches it nothing;
* negatives: :data:`NEGATIVES_PER_POSITIVE` × as many candidate pairs without a recorded
  link, drawn at random. Unrecorded true links can be among them, as in real use.

The ordered type pairs that get their own features are those seen at least
:data:`MIN_PAIR_SUPPORT` times among the positives.

**Cross-fitting.** Every pair goes to one of :data:`FOLDS` folds by a stable hash; the
pairs of fold k are scored by a model trained on the positives and on negatives from the
other folds only, so no pair is scored by a model that saw it as a negative. The model
used by the application is trained on all folds.

**Explanation.** Features are standardised, so ``coefficient × standardised value`` is the
contribution of a feature to the log-odds. Contributions are grouped into what an analyst
reads: distance (with its type-pair product), time apart (likewise), the type pair, the
description, the place, shared persons, time of day, weekday, same type and the rule.
"""

from __future__ import annotations

import zlib
from collections import Counter
from collections.abc import Sequence
from dataclasses import dataclass

import numpy as np
import pandas as pd
from sklearn.linear_model import LogisticRegression
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler

from fgml.events.data import EventData
from fgml.events.features import BASE, pair_features, pair_types, type_pair_columns
from fgml.events.text import TextIndex

NEGATIVES_PER_POSITIVE = 10
FOLDS = 5
MIN_PAIR_SUPPORT = 3
#: Strength of the L2 penalty (scikit-learn's alpha = 1 / C).
ALPHA = 1.0

#: Readable groups of features for explanations.
GROUPS = {
    "log_km": "distance",
    "log_hours": "time apart",
    "same_location": "same place",
    "shared_persons": "shared persons",
    "text": "description",
    "text_cross_type": "description",
    "rare_words": "description",
    "hour_diff": "time of day",
    "same_weekday": "weekday",
    "same_type": "same type",
    "rule_getaway": "getaway rule",
}


def group_of(column: str) -> str:
    if column.startswith("pair:"):
        if column.endswith("×log_km"):
            return "distance"
        if column.endswith("×log_hours"):
            return "time apart"
        return "type pair"
    return GROUPS[column]


@dataclass
class EventLinkModel:
    pipeline: object
    columns: list[str]
    type_pairs: list[str]
    n_pos: int
    n_neg: int

    def features(self, data: EventData, text: TextIndex, frame: pd.DataFrame) -> pd.DataFrame:
        return pair_features(data, text, frame, self.type_pairs)

    def score(self, features: pd.DataFrame) -> np.ndarray:
        return self.pipeline.predict_proba(features[self.columns])[:, 1]

    def coefficients(self) -> pd.Series:
        return pd.Series(self.pipeline[-1].coef_[0], index=self.columns)

    def contributions(self, features: pd.DataFrame) -> pd.DataFrame:
        """Contribution of each feature group to the log-odds, one row per pair."""
        scaler, logit = self.pipeline[0], self.pipeline[-1]
        z = (features[self.columns].to_numpy(float) - scaler.mean_) / scaler.scale_
        parts = pd.DataFrame(z * logit.coef_[0], columns=self.columns, index=features.index)
        return parts.T.groupby([group_of(c) for c in self.columns]).sum().T


def fit(features: pd.DataFrame, labels: np.ndarray, columns: Sequence[str], type_pairs: Sequence[str]) -> EventLinkModel:
    pipeline = make_pipeline(StandardScaler(), LogisticRegression(alpha=ALPHA, max_iter=5000))
    pipeline.fit(features[list(columns)], labels)
    return EventLinkModel(pipeline, list(columns), list(type_pairs), int(labels.sum()), int((~labels).sum()))


def fold_of(frame: pd.DataFrame) -> np.ndarray:
    return np.array([zlib.crc32(f"{a}|{b}".encode()) % FOLDS for a, b in zip(frame["a"], frame["b"])])


def kept_type_pairs(data: EventData, positives: pd.DataFrame) -> list[str]:
    counts = Counter(pair_types(data, positives))
    return sorted(p for p, n in counts.items() if n >= MIN_PAIR_SUPPORT)


def training_frame(data: EventData, candidates: pd.DataFrame, seed: int) -> tuple[pd.DataFrame, np.ndarray]:
    """Recorded candidate links (True) and a seeded sample of the other candidates (False)."""
    recorded = np.array([(a, b) in data.links for a, b in zip(candidates["a"], candidates["b"])])
    positives = candidates[recorded][["a", "b"]]
    pool = candidates[~recorded][["a", "b"]].reset_index(drop=True)
    n = min(len(pool), NEGATIVES_PER_POSITIVE * len(positives))
    chosen = np.sort(np.random.default_rng(seed).choice(len(pool), size=n, replace=False))
    frame = pd.concat([positives, pool.iloc[chosen]], ignore_index=True)
    return frame, np.r_[np.ones(len(positives), bool), np.zeros(n, bool)]


def train(
    data: EventData, text: TextIndex, candidates: pd.DataFrame, seed: int = 0, columns: Sequence[str] | None = None
) -> EventLinkModel:
    """The model trained on all candidates (the one the application uses)."""
    frame, labels = training_frame(data, candidates, seed)
    pairs = kept_type_pairs(data, frame[labels])
    x = pair_features(data, text, frame, pairs)
    return fit(x, labels, columns if columns is not None else BASE + type_pair_columns(pairs), pairs)


def cross_fit(
    data: EventData,
    text: TextIndex,
    candidates: pd.DataFrame,
    pairs: pd.DataFrame,
    seed: int = 0,
    drop: Sequence[str] = (),
) -> tuple[np.ndarray, EventLinkModel]:
    """Cross-fitted probabilities of ``pairs`` and the model trained on all folds.

    ``drop`` leaves feature groups out (e.g. ``["description"]`` for the ablation without text).
    """
    frame, labels = training_frame(data, candidates, seed)
    type_pairs = kept_type_pairs(data, frame[labels])
    x_train = pair_features(data, text, frame, type_pairs)
    columns = [c for c in BASE + type_pair_columns(type_pairs) if group_of(c) not in drop]
    x_pairs = pair_features(data, text, pairs, type_pairs)

    train_fold, pair_fold = fold_of(frame), fold_of(pairs)
    scores = np.empty(len(pairs))
    for k in range(FOLDS):
        keep = labels | (train_fold != k)
        model = fit(x_train[keep], labels[keep], columns, type_pairs)
        mask = pair_fold == k
        if mask.any():
            scores[mask] = model.score(x_pairs[mask])
    return scores, fit(x_train, labels, columns, type_pairs)
