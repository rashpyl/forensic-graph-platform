"""Positives, baselines and metrics for event-link prediction.

**What counts as found.** A *group* is an event chain of the ground truth or a crew's
series. Inside a group, the recorded links split the events into *components* (events
connected by recorded links, directly or through others). A pair of events of one group
in **different** components is a positive: suggesting it joins two cases that belong
together. A pair in the same component but not directly linked is left out (it is
already implied); recorded pairs are never scored. Every other candidate pair is a
negative — including decoys.

**Metrics.**

* pair level: ROC-AUC and AP (:func:`fgml.metrics.pair_metrics`), per scenario and over
  all scenarios except stalking (whose victims have many episodes each, so its pairs would
  outnumber the rest);
* case level: a pair of components is *recovered at k* if some event of one has an event
  of the other among its k best suggestions; recall@k = recovered / all component pairs
  (also those outside the candidates, which can never be recovered);
* as shown in the application: every event's best :data:`SHOWN` suggestions with
  probability ≥ :data:`THRESHOLD` — precision of these suggestions, recall of component
  pairs, and how many decoy events get a suggestion.
"""

from __future__ import annotations

from collections import defaultdict
from dataclasses import dataclass
from itertools import combinations

import numpy as np
import pandas as pd

from fgml import metrics
from fgml.events.data import EventData, pair

SHOWN = 5
THRESHOLD = 0.3
KS = (1, 5)


@dataclass
class Labels:
    """Candidate pairs to score, with their labels, and the component pairs per group."""

    pairs: pd.DataFrame  # a, b, label, scenario (of the positive, else "")
    components: dict[tuple[str, int], list[set[str]]]  # (scenario, group id) -> components
    coverage: dict[str, float]  # scenario -> share of positive pairs that are candidates


def groups(data: EventData) -> list[tuple[str, int, tuple[str, ...]]]:
    truth = data.truth
    out = [(c.scenario, c.id, c.events) for c in truth.chains]
    out += [("series", s.id, s.events) for s in truth.series]
    return out


def _components(events: tuple[str, ...], links: set[tuple[str, str]]) -> list[set[str]]:
    parent = {e: e for e in events}

    def find(x: str) -> str:
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x

    for a, b in combinations(events, 2):
        if pair(a, b) in links:
            parent[find(a)] = find(b)
    out: dict[str, set[str]] = defaultdict(set)
    for e in events:
        out[find(e)].add(e)
    return sorted(out.values(), key=lambda c: min(c))


def label(data: EventData, candidates: pd.DataFrame) -> Labels:
    positive: dict[tuple[str, str], str] = {}
    implied: set[tuple[str, str]] = set()
    components: dict[tuple[str, int], list[set[str]]] = {}
    for scenario, gid, events in groups(data):
        parts = _components(events, data.links)
        components[(scenario, gid)] = parts
        for i, part in enumerate(parts):
            implied.update(pair(a, b) for a, b in combinations(sorted(part), 2))
            for other in parts[i + 1 :]:
                positive.update({pair(a, b): scenario for a in part for b in other})

    keys = list(zip(candidates["a"], candidates["b"]))
    keep = [k not in data.links and (k in positive or k not in implied) for k in keys]
    frame = candidates.loc[keep, ["a", "b"]].reset_index(drop=True)
    frame["scenario"] = [positive.get(k, "") for k in zip(frame["a"], frame["b"])]
    frame["label"] = frame["scenario"] != ""

    in_candidates = set(zip(frame["a"], frame["b"]))
    coverage = {}
    for scenario in sorted(set(positive.values())):
        pos = [k for k, s in positive.items() if s == scenario]
        coverage[scenario] = sum(k in in_candidates for k in pos) / len(pos)
    return Labels(frame, components, coverage)


def ranked(pairs: pd.DataFrame, scores: np.ndarray) -> pd.DataFrame:
    """Each pair twice, once from each event, best first per event (score > 0 only)."""
    key = np.random.default_rng(0).random(len(pairs))
    both = pd.concat(
        [
            pd.DataFrame({"event": pairs["a"], "other": pairs["b"], "score": scores, "key": key}),
            pd.DataFrame({"event": pairs["b"], "other": pairs["a"], "score": scores, "key": key}),
        ],
        ignore_index=True,
    )
    both = both[both["score"] > 0].sort_values(["event", "score", "key"], ascending=[True, False, True], kind="mergesort")
    both["rank"] = both.groupby("event").cumcount()
    return both


def case_hits(labels: Labels, top: pd.DataFrame) -> dict[str, list[bool]]:
    """Per scenario, for every pair of components: recovered by the suggestions in ``top``?

    ``all chains`` collects every scenario except the series.
    """
    suggested = set(zip(top["event"], top["other"]))
    found: dict[str, list[bool]] = defaultdict(list)
    for (scenario, _), parts in labels.components.items():
        for x, y in combinations(parts, 2):
            hit = any((a, b) in suggested or (b, a) in suggested for a in x for b in y)
            found[scenario].append(hit)
            if scenario != "series":
                found["all chains"].append(hit)
    return found


def case_recall(labels: Labels, top: pd.DataFrame, scenarios: list[str]) -> dict[str, float]:
    """Share of component pairs recovered by the suggestions in ``top`` (event, other)."""
    found = case_hits(labels, top)
    return {s: float(np.mean(found[s])) if found[s] else float("nan") for s in [*scenarios, "all chains"]}


def evaluate(data: EventData, labels: Labels, scores: np.ndarray, n_boot: int = metrics.N_BOOT) -> pd.DataFrame:
    """Pair-level and case-level metrics per scenario for one scoring of ``labels.pairs``."""
    frame = labels.pairs
    scenarios = sorted({s for s, _ in labels.components})
    rows = []
    neg = scores[~frame["label"].to_numpy()]
    order = ranked(frame, scores)
    hits = {k: case_hits(labels, order[order["rank"] < k]) for k in KS}
    for scenario in scenarios + ["all chains"]:
        if scenario == "all chains":
            mask = frame["label"] & ~frame["scenario"].isin(["stalking", "series"])
        else:
            mask = frame["scenario"] == scenario
        pos = scores[mask.to_numpy()]
        row = {"scenario": scenario, "positives": int(mask.sum())}
        if len(pos):
            row.update(metrics.pair_metrics(pos, neg, n_boot=n_boot))
        row["cases"] = len(hits[KS[0]][scenario])
        for k in KS:
            row[f"case_r@{k}"] = float(np.mean(hits[k][scenario])) if hits[k][scenario] else float("nan")
        row["coverage"] = labels.coverage.get(scenario, float("nan")) if scenario != "all chains" else float("nan")
        rows.append(row)
    return pd.DataFrame(rows)


def as_shown(data: EventData, labels: Labels, scores: np.ndarray) -> dict[str, float]:
    """What the analyst sees: top :data:`SHOWN` per event with probability ≥ :data:`THRESHOLD`."""
    frame = labels.pairs
    order = ranked(frame, scores)
    shown = order[(order["rank"] < SHOWN) & (order["score"] >= THRESHOLD)]
    is_positive = dict(zip(zip(frame["a"], frame["b"]), frame["label"]))
    unique = {pair(a, b) for a, b in zip(shown["event"], shown["other"])}
    scenarios = sorted({s for s, _ in labels.components})
    recall = case_recall(labels, shown, scenarios)
    decoy_events = {e for _, events in data.truth.decoys for e in events}
    with_suggestion = set(shown["event"])
    nearby = [events for kind, events in data.truth.decoys if kind == "nearbyBurglaryAndSpeeding"]
    out = {
        "suggestions": len(unique),
        "precision": float(np.mean([is_positive[p] for p in unique])) if unique else float("nan"),
        "events_with_suggestions": len(with_suggestion) / len(data.events),
        "decoy_events_with_suggestions": len(decoy_events & with_suggestion) / len(decoy_events) if decoy_events else float("nan"),
        "nearby_decoy_pairs_suggested": float(np.mean([pair(*e) in unique for e in nearby])) if nearby else float("nan"),
    }
    out.update({f"recall {s}": v for s, v in recall.items()})
    return out


def baselines(features: pd.DataFrame) -> dict[str, np.ndarray]:
    """Single-signal scores, all > 0 for a non-trivial pair."""
    return {
        "distance only": 1 / (1 + np.expm1(features["log_km"].to_numpy())),
        "time only": 1 / (1 + np.expm1(features["log_hours"].to_numpy())),
        "text only": features["text"].to_numpy(),
        "getaway rule only": features["rule_getaway"].to_numpy() + 1e-6 * features["text"].to_numpy(),
    }
