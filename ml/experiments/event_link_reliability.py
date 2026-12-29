"""Reliability of the probabilities the application shows for event links.

For every dataset the batch job's suggestions are computed (:func:`fgml.events.suggest.compute`,
nothing is written to the database) and cut as the application shows them: the best 5 per
event with probability ≥ 0.3. A shown pair is *correct* if both events belong to one chain
or one series of the ground truth. The pairs are grouped by the shown probability; a
calibrated model would be correct in about that share of the pairs of each group.

Writes ``results/event_link_reliability.csv``.

Usage: ``python -m experiments.event_link_reliability`` (about a minute).
"""

from __future__ import annotations

from collections import defaultdict
from pathlib import Path

import pandas as pd

from fgml.events import data as D
from fgml.events import suggest as S

RESULTS = Path(__file__).resolve().parents[1] / "results"
DATABASES = ["fg_ev_10k", "fg_ev_10k_s43", "fg_ev_10k_s44"]
SHOWN, THRESHOLD = 5, 0.3
BINS = [(0.3, 0.5), (0.5, 0.7), (0.7, 0.9), (0.9, 0.99), (0.99, 1.0)]


def shown(rows: pd.DataFrame) -> pd.DataFrame:
    """The pairs some event shows: among its SHOWN best, probability ≥ THRESHOLD."""
    per: dict[str, list[tuple[float, str, str]]] = defaultdict(list)
    for a, b, p in zip(rows["a"], rows["b"], rows["probability"]):
        per[a].append((p, a, b))
        per[b].append((p, a, b))
    keep = {(a, b, p) for lst in per.values() for p, a, b in sorted(lst, reverse=True)[:SHOWN] if p >= THRESHOLD}
    return pd.DataFrame(sorted(keep), columns=["a", "b", "probability"])


def groups(truth: D.Truth) -> dict[str, set[tuple[str, int]]]:
    out: dict[str, set[tuple[str, int]]] = defaultdict(set)
    for c in truth.chains:
        for e in c.events:
            out[e].add(("chain", c.id))
    for s in truth.series:
        for e in s.events:
            out[e].add(("series", s.id))
    return out


def main() -> None:
    frames = []
    for database in DATABASES:
        data = D.load(database)
        rows, _, _ = S.compute(data)
        pairs = shown(rows)
        g = groups(data.truth)
        pairs["correct"] = [bool(g.get(a, set()) & g.get(b, set())) for a, b in zip(pairs["a"], pairs["b"])]
        pairs["database"] = database
        frames.append(pairs)
    pooled = pd.concat(frames)
    out = []
    for lo, hi in BINS:
        part = pooled[(pooled["probability"] >= lo) & ((pooled["probability"] < hi) | (hi == 1.0))]
        out.append({"from": lo, "to": hi, "pairs": len(part), "mean_probability": round(part["probability"].mean(), 3),
                    "share_correct": round(part["correct"].mean(), 3)})
    out.append({"from": THRESHOLD, "to": 1.0, "pairs": len(pooled), "mean_probability": round(pooled["probability"].mean(), 3),
                "share_correct": round(pooled["correct"].mean(), 3)})
    table = pd.DataFrame(out)
    RESULTS.mkdir(exist_ok=True)
    table.to_csv(RESULTS / "event_link_reliability.csv", index=False)
    print(table.to_string(index=False))


if __name__ == "__main__":
    main()
