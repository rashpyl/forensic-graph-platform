"""Batch job: learn from the history of all cases and store a forecast for every case.

Run against the application's database (or a generated one)::

    python -m fgml.forecast.job --database forensic [--as-of 2026-10-05]

For every case (at least 2 events joined by recorded links) it stores the probability of
another event within 7 and 30 days, and, if there is one, its likely type, hours, weekdays
and places (:mod:`fgml.forecast.model`). One transaction adds a row to ``forecast_runs`` and
replaces ``case_forecasts``. A forecast is a hypothesis about a case, never a record: the job
writes to no other table.

``--as-of`` is the moment the forecast is made from; nothing after it is used, neither for
learning nor for the case. The default is the time of the latest event in the database (a
database in daily use has events up to today). An earlier moment replays the past: the
application then shows what really followed next to the forecast.

The tables are created by the application's migrations; this job only fills them.
"""

from __future__ import annotations

import argparse
import json
import os
import time
from datetime import UTC, datetime

import numpy as np
import pandas as pd
import psycopg

from fgml.data.synthetic import DEFAULT_DSN
from fgml.events import data as D
from fgml.events.data import EventType
from fgml.events.explain import distance, duration
from fgml.forecast import cases as C
from fgml.forecast import model as M

MODEL_VERSION = "case-forecast-1"
#: Below this many past continuations of cases nothing is learned and nothing is stored.
MIN_EXAMPLES = 20
FACTORS = 4
PLACES = 3


def factor_text(group: str, h: C.History, case: tuple[int, ...], at: float) -> str:
    """The value behind a group of features, in words."""
    i = np.array(case)
    if group == "time since the last event":
        return f"last event {duration((at - h.time[i[-1]]) / 3600)} before the forecast"
    if group == "usual interval":
        return f"an event every {duration((h.time[i[-1]] - h.time[i[0]]) / 3600 / (len(i) - 1))} on average"
    if group == "number of events":
        recent = int(np.sum(h.time[i] > at - 30 * C.DAY))
        return f"{len(i)} events, {recent} of them in the last 30 days"
    if group == "distance between the places":
        spread = C.spread_km(h, case)
        return f"places up to {distance(spread)} from the last one" if spread >= 0.05 else "all at one place"
    kinds = {EventType(t).label for t in h.type[i]}
    return f"{'all' if len(kinds) == 1 else 'last'}: {EventType(h.type[i[-1]]).label}"


def compute(data: D.EventData, as_of: float | None = None) -> tuple[list[dict], M.ForecastModel, float]:
    """A forecast for every case at ``as_of``, the model, and the moment used."""
    h = C.History.of(data)
    at = h.time[-1] if as_of is None else as_of
    snaps = C.snapshots(h, h.time[0], at, max(M.HORIZONS))
    trans = C.transitions(h, h.time[0], at)
    continued = sum(s.next_event is not None for s in snaps)
    if min(continued, len(trans)) < MIN_EXAMPLES:
        raise ValueError(f"Only {len(trans)} past continuations of cases; at least {MIN_EXAMPLES} are needed to learn.")
    model = M.ForecastModel.fit(h, snaps, trans, at)

    cases = h.cases(at)
    x = M.continuation_features(h, [(c, at) for c in cases])
    p = {d: model.whether[d].predict(x) for d in M.HORIZONS}
    # The nearer horizon is a part of the longer one; two separate models can disagree slightly.
    p[7] = np.minimum(p[7], p[30])
    parts = model.whether[30].contributions(x)
    out = []
    for k, case in enumerate(cases):
        last = h.type[case[-1]]
        types = model.type.predict(h.type, case, last)
        places, share, radius = model.place.predict(h, case)
        effects = parts.iloc[k].sort_values(key=np.abs, ascending=False).head(FACTORS)
        out.append({
            "event_ids": [str(h.ids[e]) for e in case],
            "last_event_at": h.time[case[-1]],
            "p7": round(float(p[7][k]), 4),
            "p30": round(float(p[30][k]), 4),
            "details": {
                "types": [{"type": int(t), "probability": round(float(types[t]), 4)} for t in np.argsort(-types)[:2] if types[t] >= 0.05],
                "hours": [round(float(v), 4) for v in model.hour.predict(h.hour, case, last)],
                "weekdays": [round(float(v), 4) for v in model.weekday.predict(h.weekday, case, last)],
                "places": [{"eventId": str(h.ids[q.event]), "visits": q.visits, "share": round(float(s), 4)}
                           for q, s in zip(places[:PLACES], share)],
                "radiusKm": round(max(radius, 0.05), 2),
                "factors": [{"factor": g, "effect": round(float(v), 3), "text": factor_text(g, h, case, at)}
                            for g, v in effects.items()],
            },
        })
    return out, model, at


def store(conn: psycopg.Connection, forecasts: list[dict], model: M.ForecastModel, at: float) -> int:
    with conn.transaction():
        run_id = conn.execute(
            "insert into forecast_runs (computed_at, as_of, time_zone, model_version, snapshots, continued, transitions, cases, "
            "coefficients) values (%s, %s, %s, %s, %s, %s, %s, %s, %s::jsonb) returning id",
            (
                datetime.now(UTC),
                datetime.fromtimestamp(at, UTC),
                C.TIME_ZONE,
                MODEL_VERSION,
                model.whether[30].examples,
                model.whether[30].positives,
                model.transitions,
                len(forecasts),
                json.dumps({k: round(float(v), 4) for k, v in model.whether[30].coefficients().items()}),
            ),
        ).fetchone()[0]
        conn.execute("delete from case_forecasts")
        with conn.cursor() as cur:
            cur.executemany(
                "insert into case_forecasts (event_ids, last_event_at, probability7, probability30, details, run_id) "
                "values (%s::uuid[], %s, %s, %s, %s::jsonb, %s)",
                [(f["event_ids"], datetime.fromtimestamp(f["last_event_at"], UTC), f["p7"], f["p30"], json.dumps(f["details"]), run_id)
                 for f in forecasts],
            )
    return run_id


def run(database: str, dsn: str, as_of: str | None = None) -> str:
    """Compute and store; returns the line to print. ``as_of``: a date (its end, UTC) or a time."""
    start = time.time()
    data = D.load(database, dsn=dsn)
    if data.events.empty or not data.links:
        raise ValueError("No recorded event links: there are no cases to learn from.")
    at = None
    if as_of:
        moment = pd.Timestamp(as_of)
        moment = moment.tz_localize("UTC") if moment.tzinfo is None else moment.tz_convert("UTC")
        at = (moment + pd.Timedelta(days=1) if len(as_of) == 10 else moment).timestamp()
    forecasts, model, at = compute(data, at)
    with psycopg.connect(f"{dsn} dbname={database}") as conn:
        run_id = store(conn, forecasts, model, at)
    likely = sum(f["p30"] >= 0.1 for f in forecasts)
    return (f"Forecast run {run_id}: as of {datetime.fromtimestamp(at, UTC):%Y-%m-%d %H:%M} UTC, learned from {model.whether[30].examples} "
            f"case snapshots and {model.transitions} next events, {len(forecasts)} cases stored, {likely} with a next event at 10 % or more, "
            f"{time.time() - start:.1f} s.")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--database", required=True)
    parser.add_argument("--dsn", default=os.environ.get("FG_ML_DSN", DEFAULT_DSN), help="connection without dbname")
    parser.add_argument("--as-of", default=None, help="forecast from this date or time (default: the latest event)")
    args = parser.parse_args()
    try:
        print(run(args.database, args.dsn, args.as_of))
    except ValueError as e:
        raise SystemExit(str(e)) from e


if __name__ == "__main__":
    main()
