"""Evaluation splits: what the methods see (``train``) and what they must find.

* :func:`missing_links`: the whole database is observed; positives are crew
  associations that were never recorded (``unrecorded``). Row ``hard``: positives
  never seen together as Suspect/Perpetrator, where co-occurrence cannot help.
* :func:`future_links`: what was known at T = PeriodEnd − 120 days
  (:meth:`Dataset.as_of`); positives are associations recorded after T. Rows ``crew``
  and ``noise``: noise associations join random persons and are unpredictable by
  construction.
* :func:`late_joiners`: optional; T = PeriodEnd − 60 days, positives are the
  associations of crew members who joined late.

Only pairs whose two persons are visible in ``train`` are evaluated; the others are
counted in ``invisible``. ``ignored`` are true associations that are not the target of
the task (e.g. late joiners in ``missing``): they are neither positives nor negatives.
"""

from __future__ import annotations

from collections.abc import Iterable
from dataclasses import dataclass

import numpy as np
import pandas as pd

from fgml.data.synthetic import OFFENDER_ROLES, Dataset
from fgml.graphs import Pair, co_participation

FUTURE_DAYS = 120
LATE_JOINER_DAYS = 60


@dataclass(frozen=True)
class Split:
    task: str
    dataset: str
    train: Dataset
    positives: frozenset[Pair]
    groups: dict[str, frozenset[Pair]]  # report row -> its positives
    ignored: frozenset[Pair]
    invisible: int
    cutoff: pd.Timestamp | None = None

    def __post_init__(self) -> None:
        leaked = self.positives & self.train.association_pairs()
        if leaked:
            raise ValueError(f"{len(leaked)} test positives are recorded in the training data")
        if self.cutoff is not None:
            for frame in (self.train.events, self.train.participations, self.train.associations):
                if (frame["created_at"] > self.cutoff).any():
                    raise ValueError("the training data contains rows created after the cutoff")


def _visible(pairs: Iterable[Pair], persons: set[str]) -> tuple[frozenset[Pair], int]:
    pairs = set(pairs)
    kept = frozenset(p for p in pairs if p[0] in persons and p[1] in persons)
    return kept, len(pairs) - len(kept)


def missing_links(data: Dataset) -> Split:
    truth = data.truth
    positives, invisible = _visible(truth.hidden_pairs("unrecorded"), data.persons)
    together = co_participation(data.participations, OFFENDER_ROLES)
    hard = frozenset(p for p in positives if p not in together)
    return Split(
        task="missing",
        dataset=data.name,
        train=data,
        positives=positives,
        groups={"all": positives, "hard": hard},
        ignored=frozenset(truth.hidden_pairs("lateJoiner")),
        invisible=invisible,
    )


def future_links(data: Dataset, days: int = FUTURE_DAYS) -> Split:
    truth = data.truth
    cutoff = truth.period_end - pd.Timedelta(days=days)
    train = data.as_of(cutoff)
    later = data.association_pairs() - train.association_pairs()
    positives, invisible = _visible(later, train.persons)
    noise = truth.noise_pairs()
    return Split(
        task="future",
        dataset=data.name,
        train=train,
        positives=positives,
        groups={"all": positives, "crew": positives - noise, "noise": positives & noise},
        ignored=frozenset(truth.hidden_pairs("unrecorded") | truth.hidden_pairs("lateJoiner")),
        invisible=invisible,
        cutoff=cutoff,
    )


def late_joiners(data: Dataset, days: int = LATE_JOINER_DAYS) -> Split:
    truth = data.truth
    cutoff = truth.period_end - pd.Timedelta(days=days)
    train = data.as_of(cutoff)
    positives, invisible = _visible(truth.hidden_pairs("lateJoiner"), train.persons)
    later = data.association_pairs() - train.association_pairs()
    return Split(
        task="late-joiners",
        dataset=data.name,
        train=train,
        positives=positives,
        groups={"all": positives},
        ignored=frozenset(truth.hidden_pairs("unrecorded") | later),
        invisible=invisible,
        cutoff=cutoff,
    )


def random_pairs(persons: Iterable[str], n: int, exclude: set[Pair], seed: int) -> set[Pair]:
    """``n`` distinct random pairs of ``persons`` outside ``exclude`` ("easy" negatives)."""
    people = sorted(persons)
    if n > len(people) * (len(people) - 1) // 2 - len(exclude):
        raise ValueError("not enough pairs to draw from")
    rng = np.random.default_rng(seed)
    found: set[Pair] = set()
    while len(found) < n:
        a, b = rng.integers(len(people), size=(2, 2 * (n - len(found)) + 16))
        for i, j in zip(a.tolist(), b.tolist()):
            if i == j:
                continue
            x, y = people[i], people[j]
            p = (x, y) if x < y else (y, x)
            if p not in exclude:
                found.add(p)
                if len(found) == n:
                    break
    return found
