"""Forecast of the next event of a case, checked forward in time.

Rolling origin: the model is trained on everything up to a cut-off and checked on the time
until the next cut-off, for cut-offs at 50, 60, 70, 80 and 90 % of the period and three
datasets (seeds 42-44). It learns from recorded links only; what really happened next comes
from the ground truth. So the model never sees an event after the moment it forecasts from.

* **Whether**: every case of at least 2 linked events, once a week. Is there another true
  event within 7 / 30 days? Reported for all cases and for active ones (last event at most
  30 days ago; for the others "no" is nearly always right).
* **What, when, where**: every true next event of an existing case. Is its type first, its
  hour among the 3 most likely, its weekday among the 2 most likely, its place within 500 m
  of the best / one of the 3 best places, and within the learned radius?

Baselines use no learning from other cases, or nothing but it. Intervals: 95 % bootstrap over
cases. ``--links all`` repeats it with every true link recorded, as if the analyst had
confirmed the whole of each case.

Usage: ``python -m experiments.forecast [--links recorded|all]``
"""

from __future__ import annotations

import argparse
from pathlib import Path

import numpy as np
import pandas as pd
from sklearn.metrics import average_precision_score, roc_auc_score

from fgml.events import data as D
from fgml.forecast import cases as C
from fgml.forecast import model as M
from fgml.forecast.evaluation import true_groups

RESULTS = Path(__file__).resolve().parents[1] / "results"
DATABASES = ["fg_ev_10k", "fg_ev_10k_s43", "fg_ev_10k_s44"]
CUTS = [0.5, 0.6, 0.7, 0.8, 0.9, 1.0]
NEAR_KM = 0.5
BOOT = 500


def kind(h: C.History, groups: dict, case: tuple[int, ...], truth: D.Truth) -> str:
    names = {c.id: c.scenario for c in truth.chains}
    found = sorted({names[i] if k == "chain" else "crew series" for e in case for k, i in groups.get(e, ())})
    return found[0] if len(found) == 1 else ("unrelated" if not found else "mixed")


def run(database: str, links: str) -> tuple[pd.DataFrame, pd.DataFrame]:
    data = D.load(database)
    recorded = set(data.links)
    if links == "all":
        recorded |= {D.pair(a, b) for c in data.truth.chains for a, b, _ in c.links}
        recorded |= {D.pair(a, b) for s in data.truth.series for a, b in zip(s.events, s.events[1:])}
    h = C.History.of(data, recorded)
    groups = true_groups(data, h)
    t0, t1 = h.time[0], h.time[-1]
    whether, details = [], []
    for lo, hi in zip(CUTS, CUTS[1:]):
        cut, stop = t0 + lo * (t1 - t0), t0 + hi * (t1 - t0)
        # Snapshots whose 30 days end by the cut-off: their answers are known then.
        model = M.ForecastModel.fit(h, C.snapshots(h, t0, cut, 30), C.transitions(h, t0, cut), cut)
        test = [s for s in C.snapshots(h, cut, t1, 30, groups=groups) if s.at < stop]
        if test:
            x = M.continuation_features(h, [(s.case, s.at) for s in test])
            since = np.array([(s.at - h.time[s.case[-1]]) / C.DAY for s in test])
            part = pd.DataFrame({
                "cluster": [f"{database}:{s.case[0]}" for s in test],
                "kind": [kind(h, groups, s.case, data.truth) for s in test],
                "since": since,
                "size": [len(s.case) for s in test],
            })
            for d in M.HORIZONS:
                part[f"y{d}"] = [s.next_event is not None and h.time[s.next_event] <= s.at + d * C.DAY for s in test]
                part[f"p{d}"] = model.whether[d].predict(x)
                part[f"base{d}"] = model.whether[d].positives / model.whether[d].examples
            whether.append(part)
        for t in C.transitions(h, cut, stop, groups):
            last = h.type[t.case[-1]]
            tp, hp, wp = (m.predict(v, t.case, last) for m, v in
                          ((model.type, h.type), (model.hour, h.hour), (model.weekday, h.weekday)))
            places, _, radius = model.place.predict(h, t.case)
            e = np.array([p.event for p in places])
            dist = C.km(h.lat[e], h.lon[e], h.lat[t.event], h.lon[t.event])
            visits = np.array([p.visits for p in places])
            rng = np.random.default_rng(t.event)
            habit_hours = np.bincount(h.hour[list(t.case)], minlength=24) + rng.random(24) * 1e-6
            habit_days = np.bincount(h.weekday[list(t.case)], minlength=7) + rng.random(7) * 1e-6
            top = lambda p, k: np.argsort(-p, kind="stable")[:k]
            details.append({
                "cluster": f"{database}:{t.case[0]}",
                "kind": kind(h, groups, t.case, data.truth),
                "size": len(t.case),
                "type@1": h.type[t.event] == np.argmax(tp),
                "type@1 same as last": h.type[t.event] == last,
                "hour@3": h.hour[t.event] in top(hp, 3),
                "hour@3 case only": h.hour[t.event] in top(habit_hours, 3),
                "hour@3 type only": h.hour[t.event] in top(model.hour.usual[last], 3),
                "weekday@2": h.weekday[t.event] in top(wp, 2),
                "weekday@2 case only": h.weekday[t.event] in top(habit_days, 2),
                "weekday@2 type only": h.weekday[t.event] in top(model.weekday.usual[last], 2),
                "place@1": dist[0] <= NEAR_KM,
                "place@3": dist[:3].min() <= NEAR_KM,
                "place@1 last place": C.km(h.lat[t.case[-1]], h.lon[t.case[-1]], h.lat[t.event], h.lon[t.event]) <= NEAR_KM,
                "place@1 most visited": dist[int(np.argmax(visits))] <= NEAR_KM,
                "place in radius": dist.min() <= max(radius, 0.05),
                "radius km": radius,
            })
    return pd.concat(whether), pd.DataFrame(details)


def interval(frame: pd.DataFrame, stat, seed: int = 0) -> tuple[float, float, float]:
    """Estimate and 95 % bootstrap interval, resampling cases."""
    codes = frame["cluster"].astype("category").cat.codes.to_numpy()
    size = codes.max() + 1
    rng = np.random.default_rng(seed)
    values = []
    for _ in range(BOOT):
        take = np.bincount(rng.integers(size, size=size), minlength=size)
        v = stat(frame.iloc[np.repeat(np.arange(len(frame)), take[codes])])
        if v == v:
            values.append(v)
    return stat(frame), *np.quantile(values, [0.025, 0.975])


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--links", choices=["recorded", "all"], default="recorded")
    args = parser.parse_args()
    runs = [run(db, args.links) for db in DATABASES]
    w = pd.concat([r[0] for r in runs], ignore_index=True)
    d = pd.concat([r[1] for r in runs], ignore_index=True)
    suffix = "" if args.links == "recorded" else "_all_links"
    RESULTS.mkdir(exist_ok=True)

    rows = []
    active = w[w["since"] <= 30]
    for name, part in (("all cases", w), ("active cases", active)):
        for h in M.HORIZONS:
            y = f"y{h}"
            for method, score in (("model", part[f"p{h}"]), ("most recent first", -part["since"]), ("largest first", part["size"])):
                f = part.assign(s=score.astype(float))
                ap = interval(f, lambda s: average_precision_score(s[y], s["s"]) if s[y].any() else np.nan)
                rows.append({"cases": name, "horizon_days": h, "method": method, "n": len(f), "positives": int(f[y].sum()),
                             "share": f[y].mean(), "ap": ap[0], "ap_low": ap[1], "ap_high": ap[2], "roc_auc": roc_auc_score(f[y], f["s"]),
                             "brier": ((f[y] - f["s"]) ** 2).mean() if method == "model" else np.nan,
                             "brier_base": ((f[y] - f[f"base{h}"]) ** 2).mean() if method == "model" else np.nan})
    a = pd.DataFrame(rows).round(4)
    a.to_csv(RESULTS / f"forecast_whether{suffix}.csv", index=False)
    print(a.to_string(index=False))

    rows = []
    for h in M.HORIZONS:
        for lo, hi in ((0, .05), (.05, .1), (.1, .2), (.2, .4), (.4, .6), (.6, .8), (.8, 1.01)):
            p = w[(w[f"p{h}"] >= lo) & (w[f"p{h}"] < hi)]
            if len(p):
                rows.append({"horizon_days": h, "from": lo, "to": min(hi, 1), "n": len(p), "mean_probability": p[f"p{h}"].mean(), "share_happened": p[f"y{h}"].mean()})
    c = pd.DataFrame(rows).round(3)
    c.to_csv(RESULTS / f"forecast_reliability{suffix}.csv", index=False)
    print(c.to_string(index=False))

    metrics = [m for m in d.columns if m not in ("cluster", "kind", "size")]
    rows = []
    for name, part in [("all", d), *d.groupby("kind")]:
        for m in metrics:
            if m == "radius km":
                rows.append({"kind": name, "n": len(part), "metric": m, "value": part[m].median(), "low": np.nan, "high": np.nan})
            else:
                v = interval(part[["cluster", m]], lambda s: s[m].mean())
                rows.append({"kind": name, "n": len(part), "metric": m, "value": v[0], "low": v[1], "high": v[2]})
    e = pd.DataFrame(rows).round(3)
    e.to_csv(RESULTS / f"forecast_details{suffix}.csv", index=False)
    print(e.pivot(index="metric", columns="kind", values="value").reindex(metrics).to_string())
    print(d["kind"].value_counts().to_string())
    print(e[e["kind"] == "all"].to_string(index=False))


if __name__ == "__main__":
    main()
