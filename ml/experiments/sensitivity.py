"""How the results depend on how much of a crew's associations was recorded.

    python experiments/sensitivity.py            # 1000 bootstrap resamples, ~3 min
    python experiments/sensitivity.py --n-boot 100

The four databases have the same events, persons, noise and links (seed 42) and differ
only in the share of crew associations that was recorded: 0.7 (the default,
``fg_bench_10k``), 0.5, 0.3 and 0.1. A lower share records a subset of the associations
recorded at a higher one, so the rows show the effect of that one factor.

Writes ``results/sensitivity.csv``, ``results/structure.csv`` (the person graphs
described with :func:`fgml.structure.describe`, next to the CAVIAR network) and the
figure ``docs/ml/figures/sensitivity.png``.
"""

from __future__ import annotations

import argparse
import sys
import time
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
import pandas as pd  # noqa: E402

from fgml import structure  # noqa: E402
from fgml.data import caviar, synthetic  # noqa: E402
from fgml.evaluation import classified_table, evaluate  # noqa: E402
from fgml.graphs import Variant, build  # noqa: E402
from fgml.splits import future_links, missing_links  # noqa: E402

ML_DIR = Path(__file__).resolve().parents[1]
FIGURES = ML_DIR.parent / "docs" / "ml" / "figures"
SEED = 42

#: Database per share of recorded crew associations.
SHARES = {0.7: "fg_bench_10k", 0.5: "fg_ml_10k_rs05", 0.3: "fg_ml_10k_rs03", 0.1: "fg_ml_10k_rs01"}

#: (report name, score column) of the methods compared.
METHODS = [
    ("co-occurrence", "co_offend"),
    ("CN, G-assoc", f"cn|{Variant.ASSOC}"),
    ("AA, G-assoc", f"aa|{Variant.ASSOC}"),
    ("CN, G-co-offend", f"cn|{Variant.CO_OFFEND}"),
    ("AA, G-co-offend", f"aa|{Variant.CO_OFFEND}"),
    ("PA, G-assoc", f"pa|{Variant.ASSOC}"),
    ("LR", "lr"),
]

#: (task, group) rows of the report; the noise group of future links is left out
#: because noise is unpredictable by construction and the same at every share.
ROWS = [("missing", "all"), ("missing", "hard"), ("future", "crew")]
TASKS = {"missing": missing_links, "future": future_links}


def run(n_boot: int, out: Path) -> tuple[pd.DataFrame, pd.DataFrame]:
    rows, shapes = [], []
    for share, database in SHARES.items():
        started = time.perf_counter()
        data = synthetic.load(database)
        for variant in (Variant.ASSOC, Variant.CO_OFFEND):
            shapes.append({"network": f"synthetic, recorded {share}", "graph": str(variant)}
                          | structure.describe(build(data, variant)))
        for task, make in TASKS.items():
            split = make(data)
            table, _ = classified_table(split, seed=SEED)
            for row_task, group in ROWS:
                if row_task != task:
                    continue
                for method, column in METHODS:
                    row = evaluate([(split, table)], group, column, "hard", n_boot=n_boot, seed=SEED)
                    rows.append({"recorded_share": share, "database": database, "task": task,
                                 "group": group, "method": method} | row)
        print(f"{database}: {time.perf_counter() - started:.1f} s", file=sys.stderr)

    if caviar.DATA_DIR.is_dir():
        shapes.append({"network": "CAVIAR, all phases", "graph": "calls"}
                      | structure.describe(caviar.union(caviar.load())))
    else:
        print(f"CAVIAR skipped: {caviar.DATA_DIR} not found", file=sys.stderr)

    result, shape = pd.DataFrame(rows), pd.DataFrame(shapes)
    out.mkdir(parents=True, exist_ok=True)
    result.to_csv(out / "sensitivity.csv", index=False, float_format="%.6f")
    shape.to_csv(out / "structure.csv", index=False, float_format="%.6f")
    return result, shape


def plot(result: pd.DataFrame, path: Path) -> None:
    """AP and MRR against the recorded share, one column per report row."""
    shown = ["co-occurrence", "CN, G-assoc", "AA, G-co-offend", "PA, G-assoc", "LR"]
    fig, axes = plt.subplots(2, len(ROWS), figsize=(4.2 * len(ROWS), 6.4), sharex=True, sharey="row")
    for col, (task, group) in enumerate(ROWS):
        part = result[(result["task"] == task) & (result["group"] == group)]
        for metric, row_axes in (("ap", axes[0]), ("mrr", axes[1])):
            ax = row_axes[col]
            for method in shown:
                line = part[part["method"] == method].sort_values("recorded_share")
                ax.errorbar(line["recorded_share"], line[metric],
                            yerr=[line[metric] - line[f"{metric}_lo"], line[f"{metric}_hi"] - line[metric]],
                            marker="o", markersize=3, capsize=2, label=method)
            ax.set_ylim(0, 1.02)
            ax.grid(alpha=0.3)
            if col == 0:
                ax.set_ylabel("AP" if metric == "ap" else "MRR")
            if metric == "ap":
                ax.set_title(f"{task} links, {group}")
            else:
                ax.set_xlabel("share of crew associations recorded")
    axes[0][0].legend(fontsize=8, loc="lower right")
    fig.tight_layout()
    path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(path, dpi=150)
    plt.close(fig)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--n-boot", type=int, default=1000, help="bootstrap resamples (default 1000)")
    parser.add_argument("--out", type=Path, default=ML_DIR / "results")
    parser.add_argument("--figure", type=Path, default=FIGURES / "sensitivity.png")
    args = parser.parse_args()
    result, _ = run(args.n_boot, args.out)
    plot(result, args.figure)


if __name__ == "__main__":
    main()
