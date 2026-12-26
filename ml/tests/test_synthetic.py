import json

import pandas as pd
import pytest

from fgml.data import synthetic
from fgml.data.synthetic import Dataset, GroundTruth, city_of

T = pd.Timestamp("2026-08-01T00:00:00Z")
BEFORE = pd.Timestamp("2026-07-01T00:00:00Z")
AFTER = pd.Timestamp("2026-09-01T00:00:00Z")


def _dataset() -> Dataset:
    events = pd.DataFrame(
        [
            ("e1", BEFORE, BEFORE, None, "Brno"),
            ("e2", BEFORE, AFTER, None, "Brno"),  # happened before T, entered after T
            ("e3", AFTER, AFTER, None, "Prague"),
        ],
        columns=["event_id", "occurred_at", "created_at", "location_id", "city"],
    )
    participations = pd.DataFrame(
        [
            ("e1", "a", 2, BEFORE),
            ("e1", "b", 4, BEFORE),
            ("e1", "c", 2, AFTER),  # added to a known event later
            ("e2", "d", 2, AFTER),
            ("e3", "e", 2, AFTER),
        ],
        columns=["event_id", "person_id", "role", "created_at"],
    )
    associations = pd.DataFrame(
        [("a", "b", 4, 3, BEFORE), ("a", "c", 3, 2, AFTER)],
        columns=["person_a", "person_b", "type", "confidence", "created_at"],
    )
    links = pd.DataFrame(
        [("e1", "e2", BEFORE), ("e1", "e3", AFTER)],
        columns=["from_event", "to_event", "created_at"],
    )
    return Dataset("toy", events, participations, associations, links)


def test_as_of_keeps_nothing_created_after_t():
    known = _dataset().as_of(T)

    for frame in (known.events, known.participations, known.associations, known.event_links):
        assert (frame["created_at"] <= T).all()
    assert set(known.events["event_id"]) == {"e1"}
    assert known.persons == {"a", "b"}
    assert known.association_pairs() == {("a", "b")}
    # e1 -> e2 was created before T, but e2 itself was entered after T.
    assert known.event_links.empty


def test_ground_truth_orders_pairs(tmp_path):
    path = tmp_path / "truth.json"
    path.write_text(
        json.dumps(
            {
                "seed": 1,
                "events": 10,
                "periodStart": "2024-12-01T00:00:00Z",
                "periodEnd": "2026-12-01T00:00:00Z",
                "crews": [{"id": 1, "city": "Brno", "members": [{"personId": "z", "joinedAt": None}]}],
                "hiddenAssociations": [
                    {"personAId": "z", "personBId": "a", "crewId": 1, "type": "accomplice",
                     "reason": "unrecorded", "firstSeenTogether": None},
                    {"personAId": "b", "personBId": "c", "crewId": 1, "type": "friend",
                     "reason": "lateJoiner", "firstSeenTogether": "2026-10-01T10:00:00Z"},
                ],
                "noiseAssociations": [{"personAId": "y", "personBId": "x", "type": "friend"}],
                "officers": ["o"],
            }
        )
    )

    truth = GroundTruth.read(path)

    assert truth.hidden_pairs("unrecorded") == {("a", "z")}
    assert truth.hidden_pairs("lateJoiner") == {("b", "c")}
    assert truth.noise_pairs() == {("x", "y")}
    assert truth.officers == {"o"}
    assert truth.period_end - truth.period_start == pd.Timedelta(days=730)


@pytest.mark.parametrize(
    ("address", "city"),
    [("Mokotowska 1, Warsaw", "Warsaw"), ("Hlavní 3, Brno, Czechia", "Brno"), ("Nowhere", None), (None, None)],
)
def test_city_of(address, city):
    assert city_of(address) == city


@pytest.mark.db
def test_load_bench_1k_matches_its_ground_truth():
    try:
        data = synthetic.load("fg_bench_1k")
    except Exception as error:  # no database or no ground truth file on this machine
        pytest.skip(f"fg_bench_1k is not available: {error}")

    assert len(data.events) == data.truth.events == 1000
    recorded = data.association_pairs()
    # Hidden associations are, by construction, not recorded; noise ones are.
    assert not recorded & data.truth.hidden_pairs("unrecorded")
    assert not recorded & data.truth.hidden_pairs("lateJoiner")
    assert data.truth.noise_pairs() <= recorded
    assert data.events["city"].notna().all()
