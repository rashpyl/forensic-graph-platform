"""Event-link prediction on the generator's databases with event chains.

For every dataset: candidates, labels (:mod:`fgml.events.evaluation`), the cross-fitted
logistic regression, the same without the description, and single-signal baselines.
Writes ``results/event_links.csv`` (metrics per dataset, method and scenario, plus rows
pooled over the three seeds), ``results/event_links_shown.csv`` (the model's
suggestions as the application shows them), ``results/event_link_coefficients.csv``
(the model trained on all folds) and ``results/event_link_candidates.csv`` (how many
pairs each candidate rule gives).

Usage: ``python -m experiments.event_links`` (about two minutes).
"""

from __future__ import annotations

import time
from pathlib import Path

import numpy as np
import pandas as pd

from fgml import metrics
from fgml.events import candidates as C
from fgml.events import data as D
from fgml.events import evaluation as E
from fgml.events import model as M
from fgml.events.text import TextIndex

RESULTS = Path(__file__).resolve().parents[1] / "results"
SEEDS = ["fg_ev_10k", "fg_ev_10k_s43", "fg_ev_10k_s44"]
SENSITIVITY = ["fg_ev_10k_l03", "fg_ev_10k_l01"]
MODEL = "LR"


def run(database: str, with_baselines: bool = True):
    data = D.load(database)
    text = TextIndex(data.events["description"].tolist())
    cand = C.candidates(data, text)
    labels = E.label(data, cand)
    pairs = labels.pairs[["a", "b"]]

    methods: dict[str, np.ndarray] = {}
    methods[MODEL], model = M.cross_fit(data, text, cand, pairs)
    if with_baselines:
        methods["LR without description"], _ = M.cross_fit(data, text, cand, pairs, drop=["description"])
        features = M.pair_features(data, text, pairs)
        methods.update(E.baselines(features))

    rows = []
    for name, scores in methods.items():
        table = E.evaluate(data, labels, scores)
        table.insert(0, "method", name)
        table.insert(0, "dataset", database)
        rows.append(table)
    shown = {"dataset": database, **E.as_shown(data, labels, scores=methods[MODEL])}
    counts = {
        "dataset": database,
        "events": len(data.events),
        "candidates": len(cand),
        "near": int(cand["near"].sum()),
        "series": int(cand["series"].sum()),
        "text": int(cand["text"].sum()),
        "training_positives": model.n_pos,
        "training_negatives": model.n_neg,
    }
    coef = model.coefficients().rename(database)
    return pd.concat(rows, ignore_index=True), shown, counts, coef, (labels, methods)


def pooled(runs) -> pd.DataFrame:
    """Pair metrics over the positives and negatives of all seeds together; case recall weighted by cases."""
    rows = []
    methods = list(runs[0][1].keys())
    scenarios = sorted({s for labels, _ in runs for s, _ in labels.components}) + ["all chains"]
    for method in methods:
        for scenario in scenarios:
            pos, neg, hits = [], [], {k: [] for k in E.KS}
            for labels, scores in runs:
                frame = labels.pairs
                s = scores[method]
                if scenario == "all chains":
                    mask = frame["label"] & ~frame["scenario"].isin(["stalking", "series"])
                else:
                    mask = frame["scenario"] == scenario
                pos.append(s[mask.to_numpy()])
                neg.append(s[~frame["label"].to_numpy()])
                order = E.ranked(frame, s)
                for k in E.KS:
                    hits[k] += E.case_hits(labels, order[order["rank"] < k])[scenario]
            row = {"dataset": "pooled (seeds 42-44)", "method": method, "scenario": scenario,
                   "positives": int(sum(len(p) for p in pos)), "cases": len(hits[E.KS[0]])}
            if row["positives"]:
                row.update(metrics.pair_metrics(np.concatenate(pos), np.concatenate(neg)))
            for k in E.KS:
                row[f"case_r@{k}"] = float(np.mean(hits[k])) if hits[k] else float("nan")
            rows.append(row)
    return pd.DataFrame(rows)


def main() -> None:
    start = time.time()
    tables, shown, counts, coefs, runs = [], [], [], [], []
    for database in SEEDS:
        table, s, c, coef, run_data = run(database)
        tables.append(table); shown.append(s); counts.append(c); coefs.append(coef); runs.append(run_data)
        print(f"{database}: {time.time() - start:.0f} s")
    for database in SENSITIVITY:
        table, s, c, coef, _ = run(database, with_baselines=False)
        tables.append(table); shown.append(s); counts.append(c); coefs.append(coef)
        print(f"{database}: {time.time() - start:.0f} s")
    tables.append(pooled(runs))

    RESULTS.mkdir(exist_ok=True)
    pd.concat(tables, ignore_index=True).to_csv(RESULTS / "event_links.csv", index=False, float_format="%.4f")
    pd.DataFrame(shown).to_csv(RESULTS / "event_links_shown.csv", index=False, float_format="%.4f")
    pd.DataFrame(counts).to_csv(RESULTS / "event_link_candidates.csv", index=False)
    pd.concat(coefs, axis=1).to_csv(RESULTS / "event_link_coefficients.csv", float_format="%.4f")
    print(f"done in {time.time() - start:.0f} s")


if __name__ == "__main__":
    main()
