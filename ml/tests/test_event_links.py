"""Event-link prediction on a handful of hand-made events with known answers."""

from __future__ import annotations

import numpy as np
import pandas as pd

from fgml.events import candidates as C
from fgml.events import evaluation as E
from fgml.events.data import Chain, EventData, EventType, Series, Truth, pair
from fgml.events.features import pair_features
from fgml.events.suggest import linked_case
from fgml.events.text import TextIndex, tokens

T0 = pd.Timestamp("2026-01-10 00:30", tz="UTC")


def event(eid, etype, minutes, lat, lon, text, location=None):
    return {
        "event_id": eid,
        "event_type": int(etype),
        "occurred_at": T0 + pd.Timedelta(minutes=minutes),
        "created_at": T0 + pd.Timedelta(minutes=minutes + 60),
        "latitude": lat,
        "longitude": lon,
        "location_id": location,
        "description": text,
        "city": "Brno",
    }


def dataset(links=(), truth=None) -> EventData:
    rows = [
        # A getaway chain: car stolen two months earlier in Prague, burglary, speeding 9 minutes later ~1 km away.
        event("e1", EventType.VEHICLE_THEFT, -60 * 24 * 60, 50.07, 14.43, "Owner reported a grey Kia Sportage SUV stolen."),
        event("e2", EventType.BURGLARY, 0, 49.195, 16.607, "Break-in at an electronics shop; window smashed."),
        event("e3", EventType.TRAFFIC_OFFENSE, 9, 49.203, 16.607, "A traffic camera recorded a grey Kia Sportage SUV at 119 km/h."),
        # Unrelated: far away and a year later.
        event("e4", EventType.THEFT, 365 * 24 * 60, 52.52, 13.40, "Wallet taken on a tram."),
        # Same place as e2 (same location node), ten days later, same type: a series candidate.
        event("e5", EventType.BURGLARY, 10 * 24 * 60, 49.1955, 16.6072, "Break-in at a clothing store.", location="L1"),
        event("e6", EventType.BURGLARY, 20 * 24 * 60, 49.1956, 16.6073, "Break-in at a phone shop.", location="L1"),
    ]
    persons = {"e5": frozenset({"p1"}), "e6": frozenset({"p1", "p2"})}
    return EventData(pd.DataFrame(rows), persons, {pair(*l) for l in links}, truth, "test")


def test_tokens_keep_plates_and_models_but_drop_times_and_numbers():
    assert tokens("Plate 'M68…' at 01:42, Kia Sportage at 119 km/h; serial 7F3K") == [
        "plate", "m68", "kia", "sportage", "km", "serial", "7f3k",
    ]


def test_candidates_are_near_pairs_series_and_alike_descriptions():
    data = dataset()
    text = TextIndex(data.events["description"].tolist())
    cand = C.candidates(data, text).set_index(["a", "b"])

    assert cand.loc[("e2", "e3"), "near"]                     # 9 minutes, ~1 km
    assert cand.loc[("e5", "e6"), "series"]                   # same type, same place, 10 days
    assert not cand.loc[("e5", "e6"), "near"]
    assert cand.loc[("e1", "e3"), "text"]                     # same car, two months and 200 km apart
    assert ("e1", "e4") not in cand.index and ("e3", "e4") not in cand.index


def test_features_order_the_pair_by_time_and_apply_the_getaway_rule():
    data = dataset()
    text = TextIndex(data.events["description"].tolist())
    frame = pd.DataFrame([("e3", "e2"), ("e1", "e3"), ("e5", "e6")], columns=["a", "b"])
    x = pair_features(data, text, frame, ["Burglary → Traffic offense"])

    assert x.loc[0, "rule_getaway"] == 1 and x.loc[1, "rule_getaway"] == 0
    assert np.isclose(np.expm1(x.loc[0, "log_hours"]), 9 / 60)
    assert x.loc[0, "pair:Burglary → Traffic offense"] == 1
    assert np.isclose(x.loc[0, "pair:Burglary → Traffic offense×log_km"], x.loc[0, "log_km"])
    assert x.loc[1, "text_cross_type"] > 0.3 and x.loc[1, "rare_words"] > 0  # kia, sportage, grey, suv
    assert x.loc[2, "same_location"] == 1 and np.isclose(np.expm1(x.loc[2, "shared_persons"]), 1)
    assert x.loc[2, "text_cross_type"] == 0 and x.loc[2, "same_type"] == 1


def test_positives_join_components_and_implied_pairs_are_left_out():
    chain = Chain(1, "getawayCar", "", ("e1", "e2", "e3"), (("e2", "e3", True), ("e1", "e3", False)))
    truth = Truth((chain,), (Series(1, ("e5", "e6")),), (), 0.5)
    data = dataset(links=[("e2", "e3")], truth=truth)
    cand = pd.DataFrame(sorted({pair("e1", "e3"), pair("e1", "e2"), pair("e2", "e3"), pair("e5", "e6"), pair("e2", "e5")}), columns=["a", "b"])

    labels = E.label(data, cand)
    got = {(a, b): (lbl, s) for a, b, lbl, s in zip(labels.pairs["a"], labels.pairs["b"], labels.pairs["label"], labels.pairs["scenario"])}

    assert ("e2", "e3") not in got                            # recorded: never scored
    assert got[("e1", "e3")] == (True, "getawayCar")          # joins {e1} and {e2, e3}
    assert got[("e1", "e2")] == (True, "getawayCar")
    assert got[("e5", "e6")] == (True, "series")
    assert got[("e2", "e5")] == (False, "")
    assert labels.components[("getawayCar", 1)] == [{"e1"}, {"e2", "e3"}]


def test_case_recall_counts_a_pair_of_cases_once_from_either_side():
    chain = Chain(1, "getawayCar", "", ("e1", "e2", "e3"), ())
    data = dataset(truth=Truth((chain,), (), (), 0.5))
    cand = pd.DataFrame(sorted({pair("e1", "e3"), pair("e2", "e3"), pair("e1", "e4")}), columns=["a", "b"])
    labels = E.label(data, cand)

    top = pd.DataFrame({"event": ["e3"], "other": ["e1"]})
    hits = E.case_hits(labels, top)["getawayCar"]

    assert sorted(hits) == [False, False, True]               # {e1}-{e3} found, {e1}-{e2} and {e2}-{e3} not


def test_suggestions_skip_pairs_already_in_one_case():
    case = linked_case({pair("a", "b"), pair("b", "c"), pair("x", "y")})
    assert case["a"] == case["c"]  # joined through b: not suggested
    assert case["a"] != case["x"]
    assert "z" not in case  # an unlinked event is its own case
