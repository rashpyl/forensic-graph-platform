"""Cases and their history: what was known at a moment and what happened next.

A **case** is a group of at least :data:`MIN_EVENTS` events joined by recorded event links,
directly or through other events. At a moment ``t`` only events that happened up to ``t``
(and the links among them) exist, so a case is always built from the past alone.

Two kinds of training examples come from the history of all cases:

* **snapshots**: every case at regular moments, with the answer whether it got another
  event within the horizon. They teach *whether* a case continues.
* **transitions**: every event that joined an existing case, with the case as it was just
  before. They teach *what, when and where* the next event is.

The answers come from recorded links, as an analyst has them. The evaluation passes the
true groups of the generator instead (``groups``).
"""

from __future__ import annotations

from collections import defaultdict
from dataclasses import dataclass

import numpy as np
import pandas as pd

from fgml.events.data import EventData, Pair

MIN_EVENTS = 2
DAY = 86_400.0
#: Hours and weekdays are counted in one zone, so that a habit "at 8" survives the change
#: to summer time.
TIME_ZONE = "Europe/Prague"


@dataclass(frozen=True)
class History:
    """The events as arrays, ordered by time, and the links among them."""

    ids: np.ndarray
    time: np.ndarray  # seconds since the epoch
    type: np.ndarray
    lat: np.ndarray
    lon: np.ndarray
    location: np.ndarray  # location id or ""
    hour: np.ndarray  # local hour 0..23
    weekday: np.ndarray  # Monday = 0
    neighbours: dict[int, tuple[int, ...]]  # event -> linked events

    @classmethod
    def of(cls, data: EventData, links: set[Pair] | None = None, time_zone: str = TIME_ZONE) -> History:
        ev = data.events.sort_values(["occurred_at", "event_id"], kind="mergesort").reset_index(drop=True)
        local = ev["occurred_at"].dt.tz_convert(time_zone)
        index = {e: i for i, e in enumerate(ev["event_id"])}
        near: dict[int, list[int]] = defaultdict(list)
        for a, b in sorted(data.links if links is None else links):
            near[index[a]].append(index[b])
            near[index[b]].append(index[a])
        return cls(
            ev["event_id"].to_numpy(str),
            ((ev["occurred_at"] - pd.Timestamp("1970-01-01", tz="UTC")) / pd.Timedelta(seconds=1)).to_numpy(float),
            ev["event_type"].to_numpy(int),
            ev["latitude"].to_numpy(float),
            ev["longitude"].to_numpy(float),
            ev["location_id"].fillna("").to_numpy(str),
            local.dt.hour.to_numpy(int),
            local.dt.day_of_week.to_numpy(int),
            {e: tuple(n) for e, n in near.items()},
        )

    def case_of(self, event: int, until: float) -> tuple[int, ...]:
        """The case of ``event`` made of events up to ``until``, oldest first."""
        seen, stack = {event}, [event]
        while stack:
            for other in self.neighbours.get(stack.pop(), ()):
                if other not in seen and self.time[other] <= until:
                    seen.add(other)
                    stack.append(other)
        return tuple(sorted(seen))  # indexes are in time order

    def cases(self, until: float) -> list[tuple[int, ...]]:
        """All cases of at least MIN_EVENTS events at ``until``."""
        out, done = [], set()
        for e in sorted(self.neighbours):
            if e in done or self.time[e] > until:
                continue
            case = self.case_of(e, until)
            done.update(case)
            if len(case) >= MIN_EVENTS:
                out.append(case)
        return out


@dataclass(frozen=True)
class Snapshot:
    case: tuple[int, ...]
    at: float
    #: The first event of the case after ``at``, or None.
    next_event: int | None


@dataclass(frozen=True)
class Transition:
    case: tuple[int, ...]
    event: int


def next_recorded(h: History, case: tuple[int, ...], at: float, until: float) -> int | None:
    """The first event after ``at`` that recorded links join to the case by ``until``."""
    later = [e for e in h.case_of(case[0], until) if h.time[e] > at]
    return min(later) if later else None


def next_true(h: History, case: tuple[int, ...], at: float, until: float, groups: dict[int, frozenset]) -> int | None:
    """The first event after ``at`` in a true group (chain or series) of an event of the case."""
    mine = {g for e in case for g in groups.get(e, ())}
    if not mine:
        return None
    for e in range(int(np.searchsorted(h.time, at, side="right")), int(np.searchsorted(h.time, until, side="right"))):
        if mine & groups.get(e, frozenset()):
            return e
    return None


def snapshots(h: History, start: float, end: float, horizon_days: float, step_days: float = 7.0,
              groups: dict[int, frozenset] | None = None) -> list[Snapshot]:
    """Every case at ``start``, ``start + step``, …, as long as the horizon ends by ``end``."""
    out = []
    at = start
    while at + horizon_days * DAY <= end:
        until = at + horizon_days * DAY
        for case in h.cases(at):
            nxt = next_recorded(h, case, at, until) if groups is None else next_true(h, case, at, until, groups)
            out.append(Snapshot(case, at, nxt))
        at += step_days * DAY
    return out


def transitions(h: History, start: float, end: float, groups: dict[int, frozenset] | None = None) -> list[Transition]:
    """Events in ``(start, end]`` that are the next event of a case existing just before them."""
    out = []
    if groups is None:
        for e in sorted(h.neighbours):
            if not start < h.time[e] <= end:
                continue
            before = {h.case_of(o, h.time[e] - 1) for o in h.neighbours[e] if h.time[o] < h.time[e]}
            out += [Transition(c, e) for c in sorted(before) if len(c) >= MIN_EVENTS]
        return out
    for e in sorted(groups):
        if not start < h.time[e] <= end:
            continue
        mates = [o for o in range(e) if groups.get(o, frozenset()) & groups[e] and h.time[o] < h.time[e]]
        cases = {h.case_of(o, h.time[e] - 1) for o in mates}
        # Only if e is the *next* event of the case: no other true event in between.
        out += [Transition(c, e) for c in sorted(cases) if len(c) >= MIN_EVENTS
                and next_true(h, c, h.time[c[-1]], h.time[e], groups) == e]
    return out


def spread_km(h: History, case: tuple[int, ...]) -> float:
    """The largest distance of an event of the case from its last one; events without coordinates are left out."""
    i = [e for e in case if not np.isnan(h.lat[e])]
    return float(np.max(km(h.lat[i], h.lon[i], h.lat[i[-1]], h.lon[i[-1]]))) if i else 0.0


def km(lat1, lon1, lat2, lon2):
    """Great-circle distance in kilometres (arrays or scalars)."""
    p1, p2 = np.radians(lat1), np.radians(lat2)
    a = np.sin((p2 - p1) / 2) ** 2 + np.cos(p1) * np.cos(p2) * np.sin(np.radians(np.subtract(lon2, lon1)) / 2) ** 2
    return 12_742.0 * np.arcsin(np.sqrt(np.clip(a, 0, 1)))
