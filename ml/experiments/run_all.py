"""Runs the link prediction experiments and writes the raw results to ``ml/results``.

    python experiments/run_all.py            # 10k datasets, seeds 42/43/44 (main results)
    python experiments/run_all.py --quick    # fg_bench_1k, 100 bootstrap resamples

Every row of ``link_prediction.csv`` is one (datasets, task, group, negatives, method,
graph variant). ``datasets`` is one database or ``pooled`` (the three seeds evaluated
together; conclusions are drawn from these rows). Same arguments, same numbers.
"""

from __future__ import annotations

import argparse
import sys
import time
from pathlib import Path

import pandas as pd

from fgml.data import synthetic
from fgml.evaluation import evaluate, pair_table
from fgml.graphs import Variant
from fgml.splits import future_links, missing_links

ML_DIR = Path(__file__).resolve().parents[1]
MAIN = ["fg_bench_10k", "fg_ml_10k_s43", "fg_ml_10k_s44"]
QUICK = ["fg_bench_1k"]
SEED = 42

METHODS = [("co-occurrence", "co_offend", "")] + [
    (name, f"{column}|{variant}", str(variant)) for variant in Variant for name, column in (("CN", "cn"), ("AA", "aa"))
]
TASKS = {"missing": missing_links, "future": future_links}


def run(databases: list[str], n_boot: int, out: Path) -> pd.DataFrame:
    rows = []
    tables: dict[str, list] = {task: [] for task in TASKS}
    for database in databases:
        started = time.perf_counter()
        data = synthetic.load(database)
        for task, make in TASKS.items():
            split = make(data)
            tables[task].append((split, pair_table(split, seed=SEED)))
            rows.append({"datasets": database, "task": task, "method": "invisible", "n_pos": split.invisible})
        print(f"{database}: tables in {time.perf_counter() - started:.1f} s", file=sys.stderr)

    for task, splits in tables.items():
        sets = [(db, [s]) for db, s in zip(databases, splits)]
        if len(databases) > 1:
            sets.append(("pooled", splits))
        for name, chosen in sets:
            for group in chosen[0][0].groups:
                for negatives in ("hard", "random"):
                    for method, column, variant in METHODS:
                        row = evaluate(chosen, group, column, negatives, n_boot=n_boot, seed=SEED)
                        rows.append({"datasets": name, "task": task, "group": group, "negatives": negatives,
                                     "method": method, "variant": variant} | row)

    result = pd.DataFrame(rows)
    out.mkdir(parents=True, exist_ok=True)
    result.to_csv(out / "link_prediction.csv", index=False, float_format="%.6f")
    return result


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--quick", action="store_true", help="fg_bench_1k only, 100 resamples")
    parser.add_argument("--databases", nargs="+", help="override the datasets")
    parser.add_argument("--n-boot", type=int, help="bootstrap resamples (default 1000, quick 100)")
    parser.add_argument("--out", type=Path, default=ML_DIR / "results")
    args = parser.parse_args()
    databases = args.databases or (QUICK if args.quick else MAIN)
    n_boot = args.n_boot or (100 if args.quick else 1000)
    run(databases, n_boot, args.out)


if __name__ == "__main__":
    main()
