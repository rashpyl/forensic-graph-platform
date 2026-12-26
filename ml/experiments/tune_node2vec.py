"""Chooses Node2Vec's p and q on the development dataset fg_bench_1k.

    python experiments/tune_node2vec.py

The evaluated datasets (10k, seeds 42/43/44, and CAVIAR) are never used for this.
For each (p, q) of a small grid it reports the AP of Node2Vec + LR on missing links
(all positives, hard negatives) and future links (crew), and writes
``results/node2vec_tuning.csv``. The chosen values go to ``fgml.evaluation.N2V_PARAMS``.
"""

from __future__ import annotations

import dataclasses
import itertools
from pathlib import Path

import pandas as pd

from fgml import embeddings, evaluation
from fgml.data import synthetic
from fgml.splits import future_links, missing_links

ML_DIR = Path(__file__).resolve().parents[1]
GRID = [0.25, 1.0, 4.0]


def main() -> None:
    data = synthetic.load("fg_bench_1k")
    splits = {"missing": (missing_links(data), "all"), "future": (future_links(data), "crew")}
    rows = []
    for p, q in itertools.product(GRID, GRID):
        evaluation.N2V_PARAMS = dataclasses.replace(embeddings.Node2VecParams(), p=p, q=q)
        row = {"p": p, "q": q}
        for task, (split, group) in splits.items():
            table, _ = evaluation.classified_table(split, seed=42)
            row[f"ap_{task}"] = evaluation.evaluate([(split, table)], group, "n2v", "hard", n_boot=50)["ap"]
        rows.append(row)
        print(row, flush=True)
    out = pd.DataFrame(rows)
    out["ap_mean"] = out[["ap_missing", "ap_future"]].mean(axis=1)
    out.to_csv(ML_DIR / "results" / "node2vec_tuning.csv", index=False, float_format="%.6f")
    print(out.sort_values("ap_mean", ascending=False).head(3).to_string(index=False))


if __name__ == "__main__":
    main()
