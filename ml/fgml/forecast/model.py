"""The forecast model: whether a case continues, and what, when and where.

Everything is learned from the history of all cases (:mod:`fgml.forecast.cases`), and every
part is simple enough to explain to an analyst:

* **Whether** (:class:`ContinuationModel`): logistic regression on snapshots of cases gives
  the probability of another event within the horizon (7 and 30 days). Snapshots are taken
  at regular moments and are not resampled, so the share of positives is the real one.
* **What, when** (:class:`HabitModel`, one each for the type, the hour and the weekday): the
  case's own habit is mixed with what is usual in similar cases::

      p(x) = (n * habit(x) + kappa * usual(x)) / (n + kappa)

  for a case of ``n`` events. ``kappa`` and the width of the smoothing of the habit (is an
  event at 8 evidence for 9?) are learned by maximum likelihood on the transitions,
  separately for every type of last event with enough of them: a small ``kappa`` means
  that cases of this kind repeat their own habit.
* **Where** (:class:`PlaceModel`): a conditional logit ranks the places the case has already
  used by visits and recency, and the learned radius is the distance from them within which
  80 % of the next events of similar cases happened.
"""

from __future__ import annotations

from collections import defaultdict
from dataclasses import dataclass

import numpy as np
import pandas as pd
from scipy.optimize import minimize
from sklearn.linear_model import LogisticRegression
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler

from fgml.events.data import EventType
from fgml.forecast.cases import DAY, History, Snapshot, Transition, km, spread_km

HORIZONS = (7, 30)
ALPHA = 1.0
#: A type gets its own parameters from this many training examples on.
MIN_SUPPORT = 20
RADIUS_QUANTILE = 0.8
KAPPAS = np.geomspace(0.1, 300, 40)
N_TYPES = max(EventType) + 1

GROUPS = {
    "log_since": "time since the last event",
    "since_3": "time since the last event",
    "since_14": "time since the last event",
    "since_30": "time since the last event",
    "overdue": "usual interval",
    "log_gap": "usual interval",
    "log_n": "number of events",
    "recent_30": "number of events",
    "log_spread": "distance between the places",
    "one_type": "type of events",
}


def continuation_features(h: History, cases: list[tuple[tuple[int, ...], float]]) -> pd.DataFrame:
    """One row per (case, moment); only events up to the moment are used."""
    rows = []
    for case, at in cases:
        i = np.array(case)
        since = max(0.0, (at - h.time[i[-1]]) / DAY)
        gap = max((h.time[i[-1]] - h.time[i[0]]) / DAY / (len(i) - 1), 1 / 24)
        row = {
            "log_since": np.log1p(since),
            "since_3": float(since <= 3),
            "since_14": float(since <= 14),
            "since_30": float(since <= 30),
            "overdue": np.log((since + 1) / (gap + 1)),
            "log_gap": np.log(gap),
            "log_n": np.log(len(i)),
            "recent_30": np.log1p(np.sum(h.time[i] > at - 30 * DAY)),
            "log_spread": np.log1p(spread_km(h, case)),
            "one_type": float(len(set(h.type[i])) == 1),
        }
        last = h.type[i[-1]]
        row.update({f"last_{t.name}": float(t == last) for t in EventType})
        rows.append(row)
    return pd.DataFrame(rows)


@dataclass
class ContinuationModel:
    horizon: int
    pipeline: object
    examples: int
    positives: int

    @classmethod
    def fit(cls, h: History, snaps: list[Snapshot], horizon: int) -> ContinuationModel:
        x = continuation_features(h, [(s.case, s.at) for s in snaps])
        y = np.array([s.next_event is not None and h.time[s.next_event] <= s.at + horizon * DAY for s in snaps])
        if y.all() or not y.any():
            raise ValueError(f"No case, or every case, got another event within {horizon} days; nothing to learn.")
        pipe = make_pipeline(StandardScaler(), LogisticRegression(alpha=ALPHA, max_iter=5000))
        return cls(horizon, pipe.fit(x, y), len(y), int(y.sum()))

    def predict(self, x: pd.DataFrame) -> np.ndarray:
        return self.pipeline.predict_proba(x)[:, 1]

    def contributions(self, x: pd.DataFrame) -> pd.DataFrame:
        """Contribution to the log-odds against the average snapshot, by readable group."""
        z = pd.DataFrame(self.pipeline[0].transform(x), columns=x.columns) * self.pipeline[1].coef_[0]
        return z.T.groupby(lambda c: GROUPS.get(c, "type of events")).sum().T

    def coefficients(self) -> dict[str, float]:
        return dict(zip(self.pipeline[0].feature_names_in_, self.pipeline[1].coef_[0]))


def _circular(size: int, sigma: float) -> np.ndarray:
    """Row i: a bell curve around i on a circle of ``size`` bins (``sigma`` 0: only i itself)."""
    if sigma == 0:
        return np.eye(size)
    d = np.abs(np.arange(size)[:, None] - np.arange(size)[None, :])
    k = np.exp(-0.5 * (np.minimum(d, size - d) / sigma) ** 2)
    return k / k.sum(1, keepdims=True)


@dataclass
class HabitModel:
    """Case habit mixed with the usual distribution; see the module text."""

    size: int
    usual: np.ndarray  # last type -> distribution
    #: last type (0: any) -> weight of the usual distribution, width of the smoothing
    learned: dict[int, tuple[float, float]]

    @classmethod
    def fit(cls, values: np.ndarray, h: History, trans: list[Transition], size: int, sigmas: tuple[float, ...],
            usual: np.ndarray) -> HabitModel:
        if not trans:
            return cls(size, usual, {0: (10.0, sigmas[0])})
        n = np.array([len(t.case) for t in trans], float)
        last = np.array([h.type[t.case[-1]] for t in trans])
        target = np.array([values[t.event] for t in trans])
        base = usual[last, target]
        habit = {}
        for sigma in sigmas:
            kernel = _circular(size, sigma)
            habit[sigma] = np.array([kernel[values[list(t.case)], v].mean() for t, v in zip(trans, target)])

        def best(mask: np.ndarray) -> tuple[float, float]:
            return max(
                (np.log((n[mask] * habit[sigma][mask] + k * base[mask]) / (n[mask] + k)).sum(), float(k), sigma)
                for sigma in sigmas for k in KAPPAS
            )[1:]

        learned = {0: best(np.ones(len(n), bool))}
        learned.update({int(t): best(last == t) for t in np.unique(last) if (last == t).sum() >= MIN_SUPPORT})
        return cls(size, usual, learned)

    def predict(self, values: np.ndarray, case: tuple[int, ...], last_type: int) -> np.ndarray:
        k, sigma = self.learned.get(int(last_type), self.learned[0])
        habit = _circular(self.size, sigma)[values[list(case)]].mean(0)
        return (len(case) * habit + k * self.usual[last_type]) / (len(case) + k)


def _smoothed(counts: np.ndarray, overall: np.ndarray, strength: float = 10.0) -> np.ndarray:
    """Rows of counts as distributions, pulled towards ``overall`` when there are few."""
    return (counts + strength * overall) / (counts.sum(1, keepdims=True) + strength)


@dataclass(frozen=True)
class Place:
    event: int  # the latest event of the case there (its address and location id)
    visits: int
    last_visit: float


def places_of(h: History, case: tuple[int, ...]) -> list[Place]:
    """The distinct places of a case (by location, else by coordinates); events without coordinates have none."""
    by: dict[object, list[int]] = defaultdict(list)
    for e in case:
        if np.isnan(h.lat[e]):
            continue
        by[h.location[e] or (h.lat[e], h.lon[e])].append(e)
    return [Place(v[-1], len(v), h.time[v[-1]]) for v in by.values()]


@dataclass
class PlaceModel:
    weights: np.ndarray
    radius_km: dict[int, float]  # last type (0: any) -> 80 % radius

    @staticmethod
    def _features(h: History, case: tuple[int, ...], places: list[Place]) -> np.ndarray:
        end = h.time[case[-1]]
        return np.array([
            [p.visits / len(case), float(p.event == case[-1]), np.exp(-(end - p.last_visit) / (14 * DAY))]
            for p in places
        ])

    @classmethod
    def fit(cls, h: History, trans: list[Transition]) -> PlaceModel:
        rows, distance, last = [], [], []
        for t in trans:
            ps = places_of(h, t.case)
            if not ps or np.isnan(h.lat[t.event]):
                continue
            e = np.array([p.event for p in ps])
            d = km(h.lat[e], h.lon[e], h.lat[t.event], h.lon[t.event])
            distance.append(d.min())
            last.append(h.type[t.case[-1]])
            if len(ps) > 1:
                rows.append((cls._features(h, t.case, ps), int(np.argmin(d))))
        distance, last = np.array(distance), np.array(last)

        def loss(w: np.ndarray) -> float:
            total = 0.5 * float(w @ w)
            for f, y in rows:
                s = f @ w
                total -= s[y] - np.logaddexp.reduce(s)
            return total

        w = minimize(loss, np.zeros(3)).x if rows else np.array([1.0, 0.0, 0.0])
        radius = {0: float(np.quantile(distance, RADIUS_QUANTILE)) if len(distance) else 1.0}
        radius.update({int(t): float(np.quantile(distance[last == t], RADIUS_QUANTILE))
                       for t in np.unique(last) if (last == t).sum() >= MIN_SUPPORT})
        return cls(w, radius)

    def predict(self, h: History, case: tuple[int, ...]) -> tuple[list[Place], np.ndarray, float]:
        """Places best first, their shares, and the 80 % radius in kilometres."""
        ps = places_of(h, case)
        radius = self.radius_km.get(int(h.type[case[-1]]), self.radius_km[0])
        if not ps:
            return [], np.array([]), radius
        s = self._features(h, case, ps) @ self.weights
        p = np.exp(s - np.logaddexp.reduce(s))
        order = np.argsort(-p, kind="stable")
        return [ps[i] for i in order], p[order], radius


@dataclass
class ForecastModel:
    whether: dict[int, ContinuationModel]
    type: HabitModel
    hour: HabitModel
    weekday: HabitModel
    place: PlaceModel
    transitions: int

    @classmethod
    def fit(cls, h: History, snaps: list[Snapshot], trans: list[Transition], until: float) -> ForecastModel:
        """``until``: events after it are not used, not even for the usual distributions."""
        past = h.time <= until
        t, hours, days = h.type[past], h.hour[past], h.weekday[past]

        def usual(values: np.ndarray, size: int) -> np.ndarray:
            counts = np.zeros((N_TYPES, size))
            np.add.at(counts, (t, values), 1)
            return _smoothed(counts, counts.sum(0) / counts.sum())

        # The usual next type is learned from the transitions: last type -> next type.
        moves = np.zeros((N_TYPES, N_TYPES))
        for tr in trans:
            moves[h.type[tr.case[-1]], h.type[tr.event]] += 1
        overall = np.bincount(t, minlength=N_TYPES) + 1e-9
        next_type = _smoothed(moves, overall / overall.sum())
        return cls(
            {d: ContinuationModel.fit(h, snaps, d) for d in HORIZONS},
            HabitModel.fit(h.type, h, trans, N_TYPES, (0,), next_type),
            HabitModel.fit(h.hour, h, trans, 24, (0, 0.5, 1.0, 2.0), usual(hours, 24)),
            HabitModel.fit(h.weekday, h, trans, 7, (0, 0.5, 1.0), usual(days, 7)),
            PlaceModel.fit(h, trans),
            len(trans),
        )
