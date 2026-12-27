"""Events of a generated database (or of the application's database) for event-link prediction.

Reads ``crime_events``, ``event_persons`` and ``event_links`` and, for generated data,
the event chains and decoys of the ground truth (``--event-chains``, generator README).
Pairs of events are ordered by id (``a < b``), like pairs of persons in
:mod:`fgml.data.synthetic`.
"""

from __future__ import annotations

import json
import os
from dataclasses import dataclass, field
from enum import IntEnum
from pathlib import Path

import pandas as pd
import psycopg

from fgml.data.synthetic import DEFAULT_DSN, TRUTH_DIR, city_of

Pair = tuple[str, str]

#: Generator databases with event chains and their ground truth files.
DATASETS: dict[str, str] = {
    "fg_ev_10k": "ground_truth-10000-seed42-chains.json",
    "fg_ev_10k_s43": "ground_truth-10000-seed43-chains.json",
    "fg_ev_10k_s44": "ground_truth-10000-seed44-chains.json",
    # Sensitivity: seed 42 with a lower share of recorded chain links (default 0.5).
    "fg_ev_10k_l03": "ground_truth-10000-seed42-chains-linked0.3.json",
    "fg_ev_10k_l01": "ground_truth-10000-seed42-chains-linked0.1.json",
}


class EventType(IntEnum):
    """``EventType`` of the backend, stored as int in ``crime_events.event_type``."""

    THEFT = 1
    BURGLARY = 2
    ROBBERY = 3
    ASSAULT = 4
    DRUG_OFFENSE = 5
    FRAUD = 6
    VANDALISM = 7
    PUBLIC_DISORDER = 8
    HOMICIDE = 9
    OTHER = 10
    TRAFFIC_OFFENSE = 11
    VEHICLE_THEFT = 12
    HARASSMENT = 13

    @property
    def label(self) -> str:
        return self.name.replace("_", " ").capitalize()


def pair(a: str, b: str) -> Pair:
    return (a, b) if a < b else (b, a)


@dataclass(frozen=True)
class Chain:
    """An event chain of the ground truth: its events and which of its links are recorded."""

    id: int
    scenario: str
    note: str
    events: tuple[str, ...]
    links: tuple[tuple[str, str, bool], ...]


@dataclass(frozen=True)
class Series:
    """A crew's series of the generator: same type, close places, regular interval."""

    id: int
    events: tuple[str, ...]


@dataclass(frozen=True)
class Truth:
    chains: tuple[Chain, ...]
    series: tuple[Series, ...]
    decoys: tuple[tuple[str, tuple[str, ...]], ...]
    link_share: float | None

    @classmethod
    def read(cls, path: str | os.PathLike) -> Truth:
        raw = json.loads(Path(path).read_text(encoding="utf-8"))
        chains = tuple(
            Chain(
                c["id"],
                c["scenario"],
                c["note"],
                tuple(c["events"]),
                tuple((l["fromEventId"], l["toEventId"], l["recorded"]) for l in c["links"]),
            )
            for c in raw.get("eventChains") or []
        )
        series = tuple(Series(s["id"], tuple(s["events"])) for s in raw.get("series") or [])
        decoys = tuple((d["kind"], tuple(d["events"])) for d in raw.get("decoys") or [])
        return cls(chains, series, decoys, raw.get("eventLinkRecordedShare"))


@dataclass
class EventData:
    """Events (one row each), who took part in them, and the recorded event links."""

    events: pd.DataFrame  # event_id, event_type, occurred_at, created_at, latitude, longitude, location_id, description, city
    persons: dict[str, frozenset[str]]  # event_id -> person ids
    links: set[Pair]  # recorded event links, ordered pairs
    truth: Truth | None = None
    name: str = ""
    index: dict[str, int] = field(init=False)

    def __post_init__(self) -> None:
        self.events = self.events.sort_values("event_id", kind="mergesort").reset_index(drop=True)
        self.index = {e: i for i, e in enumerate(self.events["event_id"])}


def _query(conn: psycopg.Connection, sql: str, columns: list[str]) -> pd.DataFrame:
    with conn.cursor() as cur:
        cur.execute(sql)
        return pd.DataFrame(cur.fetchall(), columns=columns)


def load(database: str, *, dsn: str | None = None, truth: str | os.PathLike | None = None) -> EventData:
    """Read events, participations and links; the truth file defaults to :data:`DATASETS`."""
    base = dsn or os.environ.get("FG_ML_DSN", DEFAULT_DSN)
    with psycopg.connect(f"{base} dbname={database}") as conn:
        events = _query(
            conn,
            "select id::text, event_type, occurred_at, created_at, latitude, longitude, location_id::text, "
            "coalesce(description, ''), address from crime_events",
            ["event_id", "event_type", "occurred_at", "created_at", "latitude", "longitude", "location_id",
             "description", "address"],
        )
        participations = _query(conn, "select crime_event_id::text, person_id::text from event_persons", ["event_id", "person_id"])
        links = _query(conn, "select from_event_id::text, to_event_id::text from event_links", ["a", "b"])

    for column in ("occurred_at", "created_at"):
        events[column] = pd.to_datetime(events[column], utc=True)
    for column in ("latitude", "longitude"):
        events[column] = events[column].astype(float)
    events["city"] = events["address"].map(city_of)
    events = events.drop(columns="address")
    persons = {e: frozenset(g) for e, g in participations.groupby("event_id")["person_id"]}
    linked = {pair(a, b) for a, b in links.itertuples(index=False)}

    path = truth if truth is not None else (TRUTH_DIR / DATASETS[database] if database in DATASETS else None)
    return EventData(events, persons, linked, Truth.read(path) if path else None, database)
