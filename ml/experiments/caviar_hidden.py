"""Hidden contacts on CAVIAR: remove known contacts at random and look for them.

The 11 phases are merged into one graph; 30 % or 50 % of its edges are removed, 20 times
each with another seed. All pairs without an edge are ranked, the removed ones are the
positives. Methods and their settings are those of the future-link experiment
(:mod:`fgml.caviar_eval`); nothing is tuned here.

Writes ``results/caviar_hidden.csv`` (one row per share, seed and method) and prints means.
The 20 runs reuse the same network, so their spread shows the effect of the choice of the
removed contacts, not the uncertainty for other networks.

    .venv/bin/python experiments/caviar_hidden.py [--data-dir DIR] [--runs 20]
"""

from __future__ import annotations

import argparse
from pathlib import Path

import numpy as np
import pandas as pd

from fgml.caviar_eval import hidden, pair_table
from fgml.data.caviar import DATA_DIR, load
from fgml.metrics import average_precision, roc_auc

SHARES = (0.3, 0.5)
METHODS = {
    "cn": "cn|calls", "aa": "aa|calls", "jaccard": "jaccard|calls", "pa": "pa|calls",
    "lr": "lr", "lr_nocalls": "lr_nocalls", "n2v": "n2v",
}
OUT = Path(__file__).resolve().parents[1] / "results" / "caviar_hidden.csv"


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--data-dir", type=Path, default=DATA_DIR)
    parser.add_argument("--runs", type=int, default=20)
    parser.add_argument("--out", type=Path, default=OUT)
    args = parser.parse_args()

    phases = load(args.data_dir)
    rows = []
    for share in SHARES:
        for seed in range(args.runs):
            table, _ = pair_table(hidden(phases, share, seed), seed)
            positive, negative = table[table["kind"] == "positive"], table[table["kind"] == "random"]
            common = {
                "share": share, "seed": seed, "n_pos": len(positive), "n_neg": len(negative),
                # share of removed contacts that still have a common contact, i.e. can be suggested
                "coverage": round(float(positive["cand|calls"].mean()), 4),
            }
            scores = {name: (positive[c].to_numpy(float), negative[c].to_numpy(float)) for name, c in METHODS.items()}
            rng = np.random.default_rng(seed)
            scores["random"] = (rng.random(len(positive)), rng.random(len(negative)))
            for name, (pos, neg) in scores.items():
                rows.append(common | {
                    "method": name, "ap": round(average_precision(pos, neg), 4), "roc_auc": round(roc_auc(pos, neg), 4),
                })
    result = pd.DataFrame(rows)
    result.to_csv(args.out, index=False)

    print(result.groupby("share")[["n_pos", "n_neg", "coverage"]].mean())
    print(result.groupby(["share", "method"], sort=False)["ap"].agg(["mean", "min", "max"]).round(3))
    wide = result.pivot(index=["share", "seed"], columns="method", values="ap")
    print("runs in which the method is better than AA:")
    print(wide.drop(columns="aa").gt(wide["aa"], axis=0).groupby("share").sum())


if __name__ == "__main__":
    main()
