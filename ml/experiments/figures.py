"""Figures of the experiment report from the CSV files in ``results``.

    python experiments/figures.py

Run after ``run_all.py``, ``sensitivity.py`` and ``officers.py``. Writes PNG files to
``docs/ml/figures``. All values are pooled over the three 10k datasets with hard
negatives unless the figure says otherwise; error bars are the 95 % bootstrap intervals.
"""

from __future__ import annotations

from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
import pandas as pd  # noqa: E402

ML_DIR = Path(__file__).resolve().parents[1]
RESULTS = ML_DIR / "results"
FIGURES = ML_DIR.parent / "docs" / "ml" / "figures"
ROWS = [("missing", "all", "missing links, all"), ("missing", "hard", "missing links, hard subgroup"),
        ("future", "crew", "future links, crew")]


def label(row: pd.Series) -> str:
    variant = row["variant"] if isinstance(row["variant"], str) and row["variant"] else ""
    return f"{row['method']}, {variant}" if variant and not row["method"].startswith("Node2Vec") else row["method"]


def ap_methods(lp: pd.DataFrame) -> None:
    fig, axes = plt.subplots(1, 3, figsize=(13, 5.2), sharey=True)
    pooled = lp[(lp["datasets"] == "pooled") & (lp["negatives"] == "hard") & (lp["method"] != "invisible")]
    order = None
    for ax, (task, group, title) in zip(axes, ROWS):
        part = pooled[(pooled["task"] == task) & (pooled["group"] == group)].copy()
        part["label"] = part.apply(label, axis=1)
        if order is None:
            order = part.sort_values("ap")["label"].tolist()
        part = part.set_index("label").loc[order]
        ax.barh(order, part["ap"], xerr=[part["ap"] - part["ap_lo"], part["ap_hi"] - part["ap"]],
                color="#6366f1", capsize=2)
        ax.set_xlim(0, 1)
        ax.set_title(title)
        ax.set_xlabel("average precision")
        ax.grid(axis="x", alpha=0.3)
    fig.tight_layout()
    fig.savefig(FIGURES / "ap_methods.png", dpi=150)
    plt.close(fig)


def recall_at_k(lp: pd.DataFrame) -> None:
    shown = [("co-occurrence", None), ("CN", "G-assoc"), ("AA", "G-co-offend"), ("LR", None), ("Node2Vec + LR", "G-co-offend")]
    ks = [1, 3, 5, 10]
    fig, axes = plt.subplots(1, 3, figsize=(13, 4), sharey=True)
    pooled = lp[(lp["datasets"] == "pooled") & (lp["negatives"] == "hard")]
    for ax, (task, group, title) in zip(axes, ROWS):
        part = pooled[(pooled["task"] == task) & (pooled["group"] == group)]
        for method, variant in shown:
            row = part[(part["method"] == method) & ((part["variant"] == variant) if variant else part["variant"].isna())]
            if row.empty:
                continue
            row = row.iloc[0]
            ax.plot(ks, [row[f"r@{k}"] for k in ks], marker="o", label=method + (f", {variant}" if variant and method != "Node2Vec + LR" else ""))
        ax.set_xticks(ks)
        ax.set_ylim(0, 1.02)
        ax.set_title(title)
        ax.set_xlabel("k (suggestions per person)")
        ax.grid(alpha=0.3)
    axes[0].set_ylabel("recall@k")
    axes[0].legend(fontsize=8, loc="lower right")
    fig.tight_layout()
    fig.savefig(FIGURES / "recall_at_k.png", dpi=150)
    plt.close(fig)


def officers(off: pd.DataFrame) -> None:
    methods = ["CN, G-co", "AA, G-co", "CN, G-co-offend", "AA, G-co-offend"]
    fig, axes = plt.subplots(1, 3, figsize=(13, 4), sharey=True)
    for ax, (task, group, title) in zip(axes, ROWS):
        part = off[(off["task"] == task) & (off["group"] == group)]
        x = range(len(methods))
        for shift, (who, colour) in zip((-0.2, 0.2), (("with officers", "#f59e0b"), ("without officers", "#6366f1"))):
            rows = part[part["officers"] == who].set_index("method").loc[methods]
            ax.bar([i + shift for i in x], rows["ap"], width=0.4, label=who, color=colour,
                   yerr=[rows["ap"] - rows["ap_lo"], rows["ap_hi"] - rows["ap"]], capsize=2)
        ax.set_xticks(list(x), methods, rotation=20, ha="right", fontsize=8)
        ax.set_ylim(0, 1.02)
        ax.set_title(title)
        ax.grid(axis="y", alpha=0.3)
    axes[0].set_ylabel("average precision (seed 42)")
    axes[0].legend(fontsize=8)
    fig.tight_layout()
    fig.savefig(FIGURES / "officers.png", dpi=150)
    plt.close(fig)


def caviar_windows(cav: pd.DataFrame, sizes: pd.DataFrame) -> None:
    shown = ["CN", "AA", "PA", "LR", "Node2Vec + LR"]
    windows = [f"t{t}" for t in sizes["t"]]
    part = cav[(cav["negatives"] == "hard") & (cav["windows"].isin(windows))]
    fig, ax = plt.subplots(figsize=(9, 4))
    for method in shown:
        rows = part[part["method"] == method].set_index("windows").loc[windows]
        ax.plot(sizes["t"], rows["ap"], marker="o", label=method)
    base = sizes["positives"] / (sizes["positives"] + sizes["hard"])
    ax.plot(sizes["t"], base, color="grey", linestyle=":", label="random ranking")
    ax.set_xlabel("window t: train on phases 1..t, predict new links of phase t+1 (positives in brackets)")
    ax.set_ylabel("average precision")
    ax.set_xticks(list(sizes["t"]), [f"{t}\n({n})" for t, n in zip(sizes["t"], sizes["positives"])])
    ax.grid(alpha=0.3)
    ax.legend(fontsize=8)
    fig.tight_layout()
    fig.savefig(FIGURES / "caviar_windows.png", dpi=150)
    plt.close(fig)


def main() -> None:
    FIGURES.mkdir(parents=True, exist_ok=True)
    lp = pd.read_csv(RESULTS / "link_prediction.csv")
    ap_methods(lp)
    recall_at_k(lp)
    officers(pd.read_csv(RESULTS / "officers.csv"))
    caviar_windows(pd.read_csv(RESULTS / "caviar.csv"), pd.read_csv(RESULTS / "caviar_windows.csv"))


if __name__ == "__main__":
    main()
