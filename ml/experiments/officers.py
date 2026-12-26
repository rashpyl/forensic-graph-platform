"""The effect of hub nodes: the same dataset with and without police officers.

    python experiments/officers.py

``fg_bench_10k`` and ``fg_ml_10k_s42_nooff`` differ only in the officers (seed 42, see
the generator's ``--no-officers``). An officer appears in many unrelated events, so in
G-co, where any shared event is an edge, officers become hubs that connect people who
do not know each other. Common Neighbours counts such a hub like any other neighbour,
Adamic–Adar gives it less weight. Writes ``results/officers.csv`` (hard negatives).
"""

from __future__ import annotations

import sys
import time
from pathlib import Path

import pandas as pd

from fgml.data import synthetic
from fgml.evaluation import classified_table, evaluate
from fgml.graphs import Variant
from fgml.splits import future_links, missing_links

ML_DIR = Path(__file__).resolve().parents[1]
SEED = 42
DATASETS = {"with officers": "fg_bench_10k", "without officers": "fg_ml_10k_s42_nooff"}
METHODS = [(f"{name}, {variant}", f"{column}|{variant}") for variant in (Variant.CO, Variant.CO_OFFEND)
           for name, column in (("CN", "cn"), ("AA", "aa"))] + [("LR", "lr")]
ROWS = [("missing", "all"), ("missing", "hard"), ("future", "crew")]
TASKS = {"missing": missing_links, "future": future_links}


def main(n_boot: int = 1000) -> None:
    rows = []
    for label, database in DATASETS.items():
        started = time.perf_counter()
        data = synthetic.load(database)
        for task, make in TASKS.items():
            split = make(data)
            table, _ = classified_table(split, seed=SEED)
            for row_task, group in ROWS:
                if row_task == task:
                    for method, column in METHODS:
                        row = evaluate([(split, table)], group, column, "hard", n_boot=n_boot, seed=SEED)
                        rows.append({"officers": label, "task": task, "group": group, "method": method} | row)
        print(f"{database}: {time.perf_counter() - started:.1f} s", file=sys.stderr)
    out = ML_DIR / "results"
    out.mkdir(parents=True, exist_ok=True)
    pd.DataFrame(rows).to_csv(out / "officers.csv", index=False, float_format="%.6f")


if __name__ == "__main__":
    main()
