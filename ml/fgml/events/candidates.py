"""Which pairs of events are compared at all.

Comparing every pair is impossible (10 000 events give 50 million pairs) and useless
(almost all are unrelated). A pair is a candidate if

* the two events are **close**: at most :data:`NEAR_KM` apart and at most
  :data:`NEAR_DAYS` days apart; or
* they are of the **same type nearby**: at most :data:`SERIES_KM` apart and at most
  :data:`SERIES_DAYS` days apart (a series repeats every week or two); or
* the descriptions are **alike**: one is among the :data:`TEXT_NEIGHBOURS` events of the
  same type, or among the :data:`TEXT_NEIGHBOURS` events of other types, whose description
  is most similar to the other's (TF-IDF cosine, see :mod:`fgml.events.text`), over the
  whole period and regardless of place — a stolen car may turn up months later in
  another country. Looking at other types separately matters: a scam's most similar
  descriptions are other scams written the same way, not the parking ticket of the
  courier's car.

Recorded links are candidates like any other pair; the caller decides what to do with them.
"""

from __future__ import annotations

import numpy as np
import pandas as pd

from fgml.events.data import EventData, Pair, pair
from fgml.events.text import TextIndex

NEAR_KM = 5.0
NEAR_DAYS = 3.0
SERIES_KM = 1.0
SERIES_DAYS = 60.0
TEXT_NEIGHBOURS = 10
#: Below this cosine two descriptions are not "alike", however few neighbours an event has.
MIN_TEXT_SIMILARITY = 0.1
EARTH_KM = 6371.0


def haversine_km(lat1, lon1, lat2, lon2) -> np.ndarray:
    lat1, lon1, lat2, lon2 = (np.radians(np.asarray(x, float)) for x in (lat1, lon1, lat2, lon2))
    h = np.sin((lat2 - lat1) / 2) ** 2 + np.cos(lat1) * np.cos(lat2) * np.sin((lon2 - lon1) / 2) ** 2
    return 2 * EARTH_KM * np.arcsin(np.sqrt(np.clip(h, 0, 1)))


def hours_since_epoch(times: pd.Series) -> np.ndarray:
    return ((times - pd.Timestamp(0, tz="UTC")) / pd.Timedelta(hours=1)).to_numpy(float)


def near_pairs(data: EventData, km: float = NEAR_KM, days: float = NEAR_DAYS, same_type: bool = False) -> set[Pair]:
    """Pairs at most ``km`` and ``days`` apart, optionally of the same type (events without coordinates are skipped)."""
    ev = data.events.dropna(subset=["latitude", "longitude"]).sort_values("occurred_at", kind="mergesort")
    ids = ev["event_id"].to_numpy()
    t = hours_since_epoch(ev["occurred_at"])
    types = ev["event_type"].to_numpy()
    lat, lon = ev["latitude"].to_numpy(), ev["longitude"].to_numpy()
    out: set[Pair] = set()
    end = 0
    for i in range(len(ids)):
        end = max(end, i + 1)
        while end < len(ids) and t[end] - t[i] <= days * 24:
            end += 1
        if end == i + 1:
            continue
        j = np.arange(i + 1, end)
        if same_type:
            j = j[types[j] == types[i]]
        close = j[haversine_km(lat[i], lon[i], lat[j], lon[j]) <= km]
        out.update(pair(ids[i], ids[k]) for k in close)
    return out


def text_pairs(data: EventData, text: TextIndex, k: int = TEXT_NEIGHBOURS, minimum: float = MIN_TEXT_SIMILARITY) -> set[Pair]:
    """Each event with its ``k`` most similar descriptions of the same type and of other types (cosine ≥ ``minimum``)."""
    ids = data.events["event_id"].to_numpy()
    out: set[Pair] = set()
    for row, neighbours, sims in text.nearest(k, groups=data.events["event_type"].to_numpy()):
        for col, sim in zip(neighbours, sims):
            if sim >= minimum:
                out.add(pair(ids[row], ids[col]))
    return out


def candidates(data: EventData, text: TextIndex) -> pd.DataFrame:
    """All candidate pairs with the reasons they are candidates (``near``, ``series``, ``text``)."""
    near = near_pairs(data)
    series = near_pairs(data, SERIES_KM, SERIES_DAYS, same_type=True)
    alike = text_pairs(data, text)
    pairs = sorted(near | series | alike)
    frame = pd.DataFrame(pairs, columns=["a", "b"])
    frame["near"] = [p in near for p in pairs]
    frame["series"] = [p in series for p in pairs]
    frame["text"] = [p in alike for p in pairs]
    return frame
