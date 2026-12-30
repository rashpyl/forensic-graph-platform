"""Forecast of the next event: cases built from the past only, and what the model learns."""

import numpy as np
import pandas as pd
import pytest

from fgml.events.data import EventData, EventType, pair
from fgml.forecast import cases as C
from fgml.forecast import job
from fgml.forecast import model as M

ZONE = "Europe/Prague"
START = pd.Timestamp("2026-01-05 00:00", tz=ZONE)  # a Monday


def make(events, links):
    """``events``: (id, type, days after START, hour, lat); all other columns are filled in."""
    frame = pd.DataFrame([
        {"event_id": i, "event_type": int(t), "occurred_at": (pd.Timestamp("2026-01-05") + pd.Timedelta(days=d, hours=hr)).tz_localize(ZONE).tz_convert("UTC"),
         "created_at": START.tz_convert("UTC"), "latitude": lat, "longitude": 14.0, "location_id": f"L{lat}",
         "description": "", "city": "Prague"}
        for i, t, d, hr, lat in events
    ])
    return EventData(frame, {}, {pair(a, b) for a, b in links})


def many_cases(n=40):
    """n harassment cases, every 3 days at 8 at one of two places, and n thefts linked once that never continue."""
    ev, links = [], []
    for k in range(n):
        for j in range(8):
            ev.append((f"h{k:02}-{j}", EventType.HARASSMENT, k * 5 + j * 3, 8, 50 + k * 0.05 + (j % 2) * 0.01))
            if j:
                links.append((f"h{k:02}-{j - 1}", f"h{k:02}-{j}"))
        ev += [(f"t{k:02}-a", EventType.THEFT, k * 5, 14, 48 + k * 0.05), (f"t{k:02}-b", EventType.THEFT, k * 5 + 1, 15, 48 + k * 0.05)]
        links.append((f"t{k:02}-a", f"t{k:02}-b"))
    return make(ev, links)


def test_a_case_knows_only_events_up_to_the_moment():
    # a and c are joined only through the later b.
    h = C.History.of(make([("a", 1, 0, 9, 50.0), ("c", 1, 1, 9, 50.0), ("b", 1, 5, 9, 50.0), ("d", 1, 9, 9, 50.0)],
                          [("a", "b"), ("b", "c"), ("c", "d")]))
    day = lambda d: (START + pd.Timedelta(days=d)).timestamp()
    assert h.cases(day(3)) == []
    assert h.cases(day(6)) == [(0, 1, 2)]
    [snap] = C.snapshots(h, day(6), day(16), horizon_days=10)
    assert snap.case == (0, 1, 2) and h.ids[snap.next_event] == "d"
    assert C.transitions(h, day(-1), day(20)) == [C.Transition((0, 1, 2), 3)]


def test_hours_are_local_across_summer_time():
    h = C.History.of(make([("a", 1, 0, 8, 50.0), ("b", 1, 120, 8, 50.0)], []))  # January and May
    assert list(h.hour) == [8, 8]
    assert (h.time[1] - h.time[0]) / 3600 == 120 * 24 - 1  # in UTC the habit moved by an hour


def test_learns_which_cases_continue_when_and_where():
    data = many_cases()
    h = C.History.of(data)
    at = (START + pd.Timedelta(days=150)).timestamp()
    forecasts, model, _ = job.compute(data, at)
    by_id = {f["event_ids"][0]: f for f in forecasts}
    # h28 (started on day 140) is running at day 150; h05 ended months ago; theft pairs never continue.
    running, ended, theft = by_id["h28-0"], by_id["h05-0"], by_id["t29-a"]
    assert running["p30"] > 0.6 > 0.1 > ended["p30"]
    assert theft["p30"] < running["p30"] / 2
    assert running["p7"] <= running["p30"]
    d = running["details"]
    assert d["types"][0]["type"] == EventType.HARASSMENT
    assert int(np.argmax(d["hours"])) == 8 and sum(d["hours"]) == pytest.approx(1, abs=0.01)
    assert len(d["places"]) == 2 and d["radiusKm"] <= 0.1
    assert any("events" in f["text"] for f in d["factors"])


def test_nothing_after_the_moment_changes_the_forecast():
    data = many_cases()
    at = (START + pd.Timedelta(days=150)).timestamp()
    past = data.events[data.events["occurred_at"] <= pd.Timestamp(at, unit="s", tz="UTC")]
    known = set(past["event_id"])
    cut = EventData(past.copy(), {}, {l for l in data.links if set(l) <= known})
    assert job.compute(data, at)[0] == job.compute(cut, at)[0]


def test_events_without_coordinates_do_not_break_the_forecast():
    data = many_cases()
    data.events.loc[data.events["event_id"].isin(["h28-0", "h28-1", "h28-2", "h28-3", "h20-4"]), ["latitude", "longitude"]] = np.nan
    f = {x["event_ids"][0]: x for x in job.compute(data, (START + pd.Timedelta(days=150)).timestamp())[0]}["h28-0"]
    assert f["details"]["places"] == [] and 0 <= f["p30"] <= 1


def test_too_little_history_is_refused():
    with pytest.raises(ValueError, match="at least"):
        job.compute(make([("a", 1, 0, 9, 50.0), ("b", 1, 1, 9, 50.0), ("c", 1, 40, 9, 50.0)], [("a", "b")]))
