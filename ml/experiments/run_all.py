"""Runs the link prediction experiments and writes the raw results to ``ml/results``.

    python experiments/run_all.py            # 10k datasets, seeds 42/43/44 (main results)
    python experiments/run_all.py --quick    # fg_bench_1k, 100 bootstrap resamples

Every row of ``link_prediction.csv`` is one (datasets, task, group, negatives, method,
graph variant). ``datasets`` is one database or ``pooled`` (the three seeds evaluated
together; conclusions are drawn from these rows). ``lr_coefficients.csv`` holds the
standardised coefficients of the logistic regression per database and task.

CAVIAR (future links, windows t = 3..10, see :mod:`fgml.caviar_eval`) is evaluated if
its files are in ``data/caviar``: ``caviar.csv`` (rows per window ``t3``…``t10`` and
``pooled``), ``caviar_windows.csv`` (sizes) and ``caviar_coefficients.csv``. Same
arguments, same numbers.
"""

from __future__ import annotations

import argparse
import sys
import time
from pathlib import Path

import pandas as pd

from fgml import caviar_eval
from fgml.data import caviar, synthetic
from fgml.evaluation import classified_table, evaluate
from fgml.graphs import Variant
from fgml.splits import future_links, missing_links

ML_DIR = Path(__file__).resolve().parents[1]
MAIN = ["fg_bench_10k", "fg_ml_10k_s43", "fg_ml_10k_s44"]
QUICK = ["fg_bench_1k"]
SEED = 42

METHODS = (
    [("co-occurrence", "co_offend", "")]
    + [(name, f"{column}|{variant}", str(variant)) for variant in Variant for name, column in (("CN", "cn"), ("AA", "aa"), ("PA", "pa"))]
    + [("LR", "lr", ""), ("LR (all recorded)", "lr_all", ""), ("Node2Vec + LR", "n2v", str(Variant.CO_OFFEND))]
)
TASKS = {"missing": missing_links, "future": future_links}
CAVIAR_METHODS = [(name, f"{column}|{caviar_eval.VARIANT}") for name, column in
                  (("CN", "cn"), ("AA", "aa"), ("Jaccard", "jaccard"), ("PA", "pa"))] + [("LR", "lr"), ("LR (no calls)", "lr_nocalls"), ("Node2Vec + LR", "n2v")]


def run(databases: list[str], n_boot: int, out: Path) -> pd.DataFrame:
    rows, coefficients = [], []
    tables: dict[str, list] = {task: [] for task in TASKS}
    for database in databases:
        started = time.perf_counter()
        data = synthetic.load(database)
        for task, make in TASKS.items():
            split = make(data)
            table, models = classified_table(split, seed=SEED)
            tables[task].append((split, table))
            for method, model in (("LR", models["lr"]), ("LR (all recorded)", models["lr_all"])):
                coefficients.append(
                    {"datasets": database, "task": task, "method": method, "train_pos": model.n_pos,
                     "train_neg": model.n_neg} | model.coefficients().to_dict()
                )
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
    pd.DataFrame(coefficients).to_csv(out / "lr_coefficients.csv", index=False, float_format="%.6f")
    return result


def run_caviar(n_boot: int, out: Path) -> pd.DataFrame:
    tables, sizes, coefficients = [], [], []
    for w in caviar_eval.windows(caviar.load()):
        table, models = caviar_eval.pair_table(w, seed=SEED)
        tables.append((w, table))
        sizes.append(caviar_eval.stats(w, table))
        for method, column in (("LR", "lr"), ("LR (no calls)", "lr_nocalls")):
            model = models[column]
            coefficients.append({"t": w.t, "method": method, "train_pos": model.n_pos, "train_neg": model.n_neg}
                                | model.coefficients().to_dict())

    rows = []
    sets = [(f"t{w.t}", [(w, table)]) for w, table in tables] + [("pooled", tables)]
    for name, chosen in sets:
        for negatives in ("hard", "random"):
            for method, column in CAVIAR_METHODS:
                row = evaluate(chosen, "all", column, negatives, n_boot=n_boot, seed=SEED)
                rows.append({"windows": name, "negatives": negatives, "method": method} | row)

    result = pd.DataFrame(rows)
    out.mkdir(parents=True, exist_ok=True)
    result.to_csv(out / "caviar.csv", index=False, float_format="%.6f")
    pd.DataFrame(sizes).to_csv(out / "caviar_windows.csv", index=False, float_format="%.6f")
    pd.DataFrame(coefficients).to_csv(out / "caviar_coefficients.csv", index=False, float_format="%.6f")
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
    if caviar.DATA_DIR.is_dir():
        run_caviar(n_boot, args.out)
    else:
        print(f"CAVIAR skipped: {caviar.DATA_DIR} not found", file=sys.stderr)


if __name__ == "__main__":
    main()
