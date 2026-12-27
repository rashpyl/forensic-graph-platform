"""What the model knows about a pair of events.

For a pair the earlier event is ``first`` and the later one ``second``:

* ``log_km`` — ``log(1 + distance in km)``;
* ``log_hours`` — ``log(1 + hours between them)``;
* ``same_location`` — both are attached to the same place (the 50 m rule);
* ``shared_persons`` — ``log(1 + persons in both)``;
* ``text`` — cosine of the TF-IDF vectors of the descriptions (:mod:`fgml.events.text`);
* ``text_cross_type`` — the same cosine when the two events are of different types, else 0:
  a burglary and a parking ticket written alike share a car or an item, while two
  burglaries are written alike anyway;
* ``rare_words`` — ``log(1 + words in both descriptions that occur in at most``
  :data:`RARE_DF` ``descriptions)``: a model, a plate fragment, a serial number;
* ``hour_diff`` — difference of the time of day, on the clock (0 same hour, 1 twelve hours);
* ``same_weekday``, ``same_type``;
* ``rule_getaway`` — an expert rule: a burglary or robbery followed by a traffic offence
  at most 3 km and 30 minutes later;
* for each **ordered type pair** the model keeps (e.g. ``Vehicle theft → Traffic offense``):
  an indicator and its products with ``log_km`` and ``log_hours``, so that distance and
  time may matter differently for different pairs (type × distance, type × time).
"""

from __future__ import annotations

from collections.abc import Sequence

import numpy as np
import pandas as pd

from fgml.events.candidates import haversine_km, hours_since_epoch
from fgml.events.data import EventData, EventType
from fgml.events.text import TextIndex

BASE = [
    "log_km", "log_hours", "same_location", "shared_persons", "text", "text_cross_type", "rare_words",
    "hour_diff", "same_weekday", "same_type", "rule_getaway",
]
RARE_DF = 50
#: Distance used when an event has no coordinates.
MISSING_KM = 1000.0
GETAWAY_KM = 3.0
GETAWAY_HOURS = 0.5


def type_pair(first: int, second: int) -> str:
    return f"{EventType(first).label} → {EventType(second).label}"


def type_pair_columns(pairs: Sequence[str]) -> list[str]:
    return [c for p in pairs for c in (f"pair:{p}", f"pair:{p}×log_km", f"pair:{p}×log_hours")]


def ordered(data: EventData, frame: pd.DataFrame) -> tuple[np.ndarray, np.ndarray]:
    """Row indices of the earlier and the later event of each pair."""
    ia = frame["a"].map(data.index).to_numpy()
    ib = frame["b"].map(data.index).to_numpy()
    t = hours_since_epoch(data.events["occurred_at"])
    swap = t[ib] < t[ia]
    return np.where(swap, ib, ia), np.where(swap, ia, ib)


def pair_types(data: EventData, frame: pd.DataFrame) -> np.ndarray:
    first, second = ordered(data, frame)
    types = data.events["event_type"].to_numpy()
    return np.array([type_pair(types[i], types[j]) for i, j in zip(first, second)], dtype=object)


def pair_features(data: EventData, text: TextIndex, frame: pd.DataFrame, type_pairs: Sequence[str] = ()) -> pd.DataFrame:
    """Features of the pairs in ``frame`` (columns ``a``, ``b``), in the same order."""
    ev = data.events
    first, second = ordered(data, frame)
    lat, lon = ev["latitude"].to_numpy(float), ev["longitude"].to_numpy(float)
    km = haversine_km(lat[first], lon[first], lat[second], lon[second])
    km = np.where(np.isnan(km), MISSING_KM, km)
    t = ev["occurred_at"]
    since = hours_since_epoch(t)
    hours = since[second] - since[first]
    clock = (t.dt.hour + t.dt.minute / 60).to_numpy()
    diff = np.abs(clock[first] - clock[second])
    location = ev["location_id"].to_numpy(object)
    types = ev["event_type"].to_numpy()
    ids = ev["event_id"].to_numpy()
    shared = np.array([len(data.persons.get(ids[i], frozenset()) & data.persons.get(ids[j], frozenset())) for i, j in zip(first, second)])

    out = pd.DataFrame(
        {
            "log_km": np.log1p(km),
            "log_hours": np.log1p(hours),
            "same_location": np.array([x is not None and x == y for x, y in zip(location[first], location[second])], float),
            "shared_persons": np.log1p(shared),
            "text": text.cosine(first, second),
            "text_cross_type": text.cosine(first, second) * (types[first] != types[second]),
            "rare_words": np.log1p(text.rare_shared(first, second, RARE_DF)),
            "hour_diff": np.minimum(diff, 24 - diff) / 12,
            "same_weekday": (t.dt.day_of_week.to_numpy()[first] == t.dt.day_of_week.to_numpy()[second]).astype(float),
            "same_type": (types[first] == types[second]).astype(float),
            "rule_getaway": (
                np.isin(types[first], [EventType.BURGLARY, EventType.ROBBERY])
                & (types[second] == EventType.TRAFFIC_OFFENSE)
                & (km <= GETAWAY_KM)
                & (hours <= GETAWAY_HOURS)
            ).astype(float),
        }
    )
    names = np.array([type_pair(types[i], types[j]) for i, j in zip(first, second)], dtype=object)
    for p in type_pairs:
        is_pair = (names == p).astype(float)
        out[f"pair:{p}"] = is_pair
        out[f"pair:{p}×log_km"] = is_pair * out["log_km"]
        out[f"pair:{p}×log_hours"] = is_pair * out["log_hours"]
    return out
