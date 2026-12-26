"""Synthetic datasets of the data generator: PostgreSQL tables plus ground truth.

The generator (``backend/tools/ForensicGraph.DataGenerator``) writes a database and
``data/synthetic/ground_truth-<events>-seed<seed>[-no-officers].json``. This module
reads both into pandas frames. The tables are read directly (``event_persons`` keeps
the roles); the ``graph_edges`` view is not used. A reader of that view must use
``DISTINCT`` and skip rows with NULL ids (DEVELOPER_GUIDE §3.9).

Person and event ids stay strings (UUIDs). Pairs of persons are always ordered,
``person_a < person_b``, so that a pair has one spelling everywhere (see :func:`pair`).

Command line: ``python -m fgml.data.synthetic fg_bench_1k`` prints the dataset sizes.
"""

from __future__ import annotations

import json
import os
import sys
from dataclasses import dataclass, replace
from enum import IntEnum
from pathlib import Path

import pandas as pd
import psycopg

REPO_ROOT = Path(__file__).resolve().parents[3]
TRUTH_DIR = REPO_ROOT / "data" / "synthetic"

#: Connection without a database name; override with the ``FG_ML_DSN`` environment variable.
DEFAULT_DSN = "host=localhost port=5433 user=forensic password=forensic"

#: Databases used in the experiments and their ground truth files (in ``TRUTH_DIR``).
DATASETS: dict[str, str] = {
    "fg_bench_1k": "ground_truth-1000-seed42.json",
    "fg_bench_10k": "ground_truth-10000-seed42.json",
    "fg_bench_50k": "ground_truth-50000-seed42.json",
    "fg_ml_10k_s43": "ground_truth-10000-seed43.json",
    "fg_ml_10k_s44": "ground_truth-10000-seed44.json",
    "fg_ml_10k_s42_nooff": "ground_truth-10000-seed42-no-officers.json",
    # Sensitivity: seed 42 with a lower share of recorded crew associations (default 0.7).
    "fg_ml_10k_rs05": "ground_truth-10000-seed42-recorded0.5.json",
    "fg_ml_10k_rs03": "ground_truth-10000-seed42-recorded0.3.json",
    "fg_ml_10k_rs01": "ground_truth-10000-seed42-recorded0.1.json",
}


class Role(IntEnum):
    """``EventRole`` of the backend, stored as int in ``event_persons.role``."""

    VICTIM = 1
    SUSPECT = 2
    WITNESS = 3
    PERPETRATOR = 4
    REPORTER = 5
    OFFICER = 6


OFFENDER_ROLES: frozenset[int] = frozenset({Role.SUSPECT, Role.PERPETRATOR})


def pair(a: str, b: str) -> tuple[str, str]:
    """An unordered pair of persons in its one canonical order."""
    return (a, b) if a < b else (b, a)


def _ordered_pairs(frame: pd.DataFrame, a: str = "person_a", b: str = "person_b") -> pd.DataFrame:
    swap = frame[a] > frame[b]
    frame.loc[swap, [a, b]] = frame.loc[swap, [b, a]].to_numpy()
    return frame


def _utc(values) -> pd.Series:
    return pd.to_datetime(values, utc=True)


@dataclass(frozen=True)
class GroundTruth:
    """What the generator knows and the database does not.

    ``hidden`` are crew associations that were never recorded: ``reason`` is
    ``unrecorded`` (missing links) or ``lateJoiner`` (a crew member who appears only at
    the end of the period). ``noise`` are recorded associations unrelated to any crew;
    they are only used to explain errors, never as labels.
    """

    seed: int
    events: int
    period_start: pd.Timestamp
    period_end: pd.Timestamp
    hidden: pd.DataFrame  # person_a, person_b, crew_id, type, reason, first_seen_together
    noise: pd.DataFrame  # person_a, person_b, type
    crew_members: pd.DataFrame  # crew_id, city, person_id, joined_at
    officers: frozenset[str]

    @classmethod
    def read(cls, path: str | os.PathLike) -> GroundTruth:
        raw = json.loads(Path(path).read_text(encoding="utf-8"))

        hidden = pd.DataFrame(
            [
                (h["personAId"], h["personBId"], h["crewId"], h["type"], h["reason"], h["firstSeenTogether"])
                for h in raw["hiddenAssociations"]
            ],
            columns=["person_a", "person_b", "crew_id", "type", "reason", "first_seen_together"],
        )
        hidden["first_seen_together"] = _utc(hidden["first_seen_together"])
        noise = pd.DataFrame(
            [(n["personAId"], n["personBId"], n["type"]) for n in raw["noiseAssociations"]],
            columns=["person_a", "person_b", "type"],
        )
        members = pd.DataFrame(
            [
                (c["id"], c["city"], m["personId"], m["joinedAt"])
                for c in raw["crews"]
                for m in c["members"]
            ],
            columns=["crew_id", "city", "person_id", "joined_at"],
        )
        members["joined_at"] = _utc(members["joined_at"])

        return cls(
            seed=raw["seed"],
            events=raw["events"],
            period_start=pd.Timestamp(raw["periodStart"]),
            period_end=pd.Timestamp(raw["periodEnd"]),
            hidden=_ordered_pairs(hidden),
            noise=_ordered_pairs(noise),
            crew_members=members,
            officers=frozenset(raw["officers"]),
        )

    def hidden_pairs(self, reason: str) -> set[tuple[str, str]]:
        """Hidden associations with the given reason (``unrecorded`` or ``lateJoiner``)."""
        rows = self.hidden[self.hidden["reason"] == reason]
        return set(zip(rows["person_a"], rows["person_b"]))

    def noise_pairs(self) -> set[tuple[str, str]]:
        return set(zip(self.noise["person_a"], self.noise["person_b"]))


@dataclass(frozen=True)
class Dataset:
    """Tables of one database, as frames.

    * ``events``: event_id, occurred_at, created_at, location_id, city
    * ``participations``: event_id, person_id, role, created_at
    * ``associations``: person_a, person_b, type, confidence, created_at (recorded)
    * ``event_links``: from_event, to_event, created_at
    """

    name: str
    events: pd.DataFrame
    participations: pd.DataFrame
    associations: pd.DataFrame
    event_links: pd.DataFrame
    truth: GroundTruth | None = None

    @property
    def persons(self) -> set[str]:
        """Everyone who takes part in an event or in a recorded association."""
        return (
            set(self.participations["person_id"])
            | set(self.associations["person_a"])
            | set(self.associations["person_b"])
        )

    def association_pairs(self) -> set[tuple[str, str]]:
        return set(zip(self.associations["person_a"], self.associations["person_b"]))

    def as_of(self, t: pd.Timestamp) -> Dataset:
        """What the analysts knew at time ``t``: only rows created at or before ``t``.

        Cuts by ``created_at`` (when the record entered the system), not by
        ``occurred_at``; an event that happened before ``t`` but was entered later is
        unknown at ``t``. Participations and links of unknown events are dropped too.
        The ground truth is kept as is.
        """
        events = self.events[self.events["created_at"] <= t]
        known = set(events["event_id"])
        parts = self.participations
        parts = parts[(parts["created_at"] <= t) & parts["event_id"].isin(known)]
        links = self.event_links
        links = links[
            (links["created_at"] <= t) & links["from_event"].isin(known) & links["to_event"].isin(known)
        ]
        associations = self.associations[self.associations["created_at"] <= t]
        return replace(
            self,
            name=f"{self.name}@{t:%Y-%m-%d}",
            events=events.reset_index(drop=True),
            participations=parts.reset_index(drop=True),
            associations=associations.reset_index(drop=True),
            event_links=links.reset_index(drop=True),
        )

    def summary(self) -> dict[str, int]:
        """Sizes for the report header."""
        out = {
            "persons": len(self.persons),
            "events": len(self.events),
            "participations": len(self.participations),
            "recorded_associations": len(self.associations),
            "event_links": len(self.event_links),
        }
        if self.truth is not None:
            out |= {
                "hidden_unrecorded": len(self.truth.hidden_pairs("unrecorded")),
                "hidden_late_joiner": len(self.truth.hidden_pairs("lateJoiner")),
                "noise_associations": len(self.truth.noise),
                "officers": len(self.truth.officers),
            }
        return out


def city_of(address: str | None) -> str | None:
    """City from an address "street N, city[, country]"."""
    if not address:
        return None
    parts = [p.strip() for p in address.split(",")]
    return parts[1] if len(parts) > 1 else None


def _query(conn: psycopg.Connection, sql: str, columns: list[str]) -> pd.DataFrame:
    with conn.cursor() as cur:
        cur.execute(sql)
        return pd.DataFrame(cur.fetchall(), columns=columns)


def load(
    database: str,
    *,
    dsn: str | None = None,
    truth: str | os.PathLike | None = None,
) -> Dataset:
    """Read a generated database and its ground truth.

    ``truth`` defaults to the file registered in :data:`DATASETS`; a database without
    a registered file is loaded without ground truth.
    """
    base = dsn or os.environ.get("FG_ML_DSN", DEFAULT_DSN)
    with psycopg.connect(f"{base} dbname={database}") as conn:
        events = _query(
            conn,
            "select id::text, occurred_at, created_at, location_id::text, address from crime_events",
            ["event_id", "occurred_at", "created_at", "location_id", "address"],
        )
        participations = _query(
            conn,
            "select crime_event_id::text, person_id::text, role, created_at from event_persons",
            ["event_id", "person_id", "role", "created_at"],
        )
        associations = _query(
            conn,
            "select person_a_id::text, person_b_id::text, type, confidence, created_at from person_associations",
            ["person_a", "person_b", "type", "confidence", "created_at"],
        )
        links = _query(
            conn,
            "select from_event_id::text, to_event_id::text, created_at from event_links",
            ["from_event", "to_event", "created_at"],
        )

    events["city"] = events.pop("address").map(city_of)
    for frame, columns in (
        (events, ["occurred_at", "created_at"]),
        (participations, ["created_at"]),
        (associations, ["created_at"]),
        (links, ["created_at"]),
    ):
        for column in columns:
            frame[column] = _utc(frame[column])

    if truth is None and database in DATASETS:
        truth = TRUTH_DIR / DATASETS[database]
    return Dataset(
        name=database,
        events=events,
        participations=participations,
        associations=_ordered_pairs(associations),
        event_links=links,
        truth=GroundTruth.read(truth) if truth is not None else None,
    )


if __name__ == "__main__":
    for name in sys.argv[1:] or ["fg_bench_1k"]:
        print(name, load(name).summary())
