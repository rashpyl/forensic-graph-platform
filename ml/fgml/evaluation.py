"""Scores the pairs of a split and computes the metrics of one report row.

:func:`pair_table` builds, for one split, a table of pairs with their kind:

* ``positive``: the split's positives;
* ``hard``: candidate pairs that are not positive. The pool is the union of the
  candidates of all graph variants, so ROC-AUC and AP are comparable between variants
  (outside a variant's candidates CN and AA are 0 anyway);
* ``random``: as many random pairs of visible persons, not recorded and not positive.

Columns: person_a, person_b, kind, key (random tie-break), co_offend, per variant
``cn|G-…``, ``aa|G-…``, ``jaccard|G-…``, ``pa|G-…`` (0 outside the variant's candidates)
and ``cand|G-…`` (the pair is a candidate of the variant). :func:`classified_table` adds the probabilities of the logistic regression
trained on the split's training data (:mod:`fgml.classifier`) and returns the models:
``lr`` (trained on the recorded associations that would be candidates) and ``lr_all``
(trained on all recorded associations, a negative result), and ``n2v``, Node2Vec
embeddings of G-co-offend with a logistic regression (:mod:`fgml.embeddings`, for
comparison only). Like CN and AA, which are 0
outside their candidates, the regression only re-ranks the candidates of
G-assoc ∪ G-co-offend (``cand|lr``, ``cand|lr_all``); other pairs get 0. Tables of several datasets (e.g. seeds 42/43/44) can be concatenated and
evaluated together.
"""

from __future__ import annotations

from collections.abc import Iterable, Sequence

import numpy as np
import pandas as pd

from fgml.candidates import candidates
from fgml import embeddings
from fgml.classifier import PairClassifier, fit_and_score, reachable_recorded
from fgml.data.synthetic import OFFENDER_ROLES
from fgml.graphs import Pair, Variant, build, co_participation
from fgml.metrics import KS, N_BOOT, pair_metrics, person_metrics, per_person
from fgml.scores import score
from fgml.splits import Split, random_pairs


#: Node2Vec parameters; p and q were chosen on fg_bench_1k, never on the evaluated data
#: (see ``experiments/tune_node2vec.py``).
N2V_PARAMS = embeddings.Node2VecParams(p=4.0, q=4.0)


def pair_table(split: Split, variants: Iterable[Variant] = tuple(Variant), seed: int = 0) -> pd.DataFrame:
    return _pair_table(split, tuple(variants), seed, classify=False)[0]


def classified_table(split: Split, seed: int = 0) -> tuple[pd.DataFrame, dict[str, PairClassifier]]:
    return _pair_table(split, tuple(Variant), seed, classify=True)


def _pair_table(
    split: Split, variants: tuple[Variant, ...], seed: int, classify: bool
) -> tuple[pd.DataFrame, dict[str, PairClassifier]]:
    train = split.train
    offend = co_participation(train.participations, OFFENDER_ROLES)
    graphs = {v: build(train, v) for v in variants}
    found = {v: candidates(g, offend) for v, g in graphs.items()}

    hard = set().union(*found.values()) - split.positives - split.ignored
    excluded = train.association_pairs() | split.positives | split.ignored
    easy = random_pairs(train.persons, len(hard), excluded, seed)

    kinds = [("positive", split.positives), ("hard", hard), ("random", easy)]
    table = pd.DataFrame(
        [(a, b, kind) for kind, pairs in kinds for a, b in sorted(pairs)],
        columns=["person_a", "person_b", "kind"],
    )
    table["key"] = np.random.default_rng(seed).random(len(table))

    unique: list[Pair] = sorted(split.positives | hard | easy)
    scored = None
    for variant, graph in graphs.items():
        s = score(graph, unique, offend)
        s = s.rename(columns={c: f"{c}|{variant}" for c in ("cn", "aa", "jaccard", "pa")})
        s[f"cand|{variant}"] = [p in found[variant] for p in zip(s["person_a"], s["person_b"])]
        s[f"pa|{variant}"] = s[f"pa|{variant}"].where(s[f"cand|{variant}"], 0)
        scored = s if scored is None else scored.merge(s.drop(columns="co_offend"), on=["person_a", "person_b"])
    table = table.merge(scored, on=["person_a", "person_b"], how="left")
    models: dict[str, PairClassifier] = {}
    if classify:
        pool = found[Variant.ASSOC] | found[Variant.CO_OFFEND]
        pairs = list(zip(table["person_a"], table["person_b"]))
        inside = np.array([p in pool for p in pairs])
        ranked = [p for p, keep in zip(pairs, inside) if keep]
        co_any = co_participation(train.participations)
        for column, reachable_only in (("lr", True), ("lr_all", False)):
            scores, models[column] = fit_and_score(train, graphs, offend, co_any, pool, ranked, seed, reachable_only)
            table[f"cand|{column}"] = inside
            table[column] = 0.0
            table.loc[inside, column] = scores
        positives = reachable_recorded(train, graphs, offend, co_any)
        scores, models["n2v"] = embeddings.fit_and_score(
            graphs[Variant.CO_OFFEND], positives, pool, ranked, N2V_PARAMS, seed)
        table["cand|n2v"] = inside
        table["n2v"] = 0.0
        table.loc[inside, "n2v"] = scores
    return table, models


def evaluate(
    tables: Sequence[tuple[Split, pd.DataFrame]],
    group: str,
    column: str,
    negatives: str = "hard",
    ks: Sequence[int] = KS,
    n_boot: int = N_BOOT,
    seed: int = 0,
) -> dict[str, float]:
    """One report row: positives of ``group`` against ``negatives`` (hard or random).

    ``column`` is a score column; graph-based scores end with ``|<variant>``. Positives
    of other groups and ignored pairs take no part. Per-person metrics are computed
    with hard negatives only (they are what the analyst would see).
    """
    pos_parts, neg_parts = [], []
    for split, table in tables:
        group_pairs = split.groups[group]
        pos = table[table["kind"] == "positive"]
        pos_parts.append(pos[[p in group_pairs for p in zip(pos["person_a"], pos["person_b"])]])
        neg_parts.append(table[table["kind"] == negatives])
    pos, neg = pd.concat(pos_parts), pd.concat(neg_parts)

    row: dict[str, float] = {"n_pos": len(pos), "n_neg": len(neg)}
    if pos.empty:
        return row
    candidate = f"cand|{column.split('|')[1]}" if "|" in column else f"cand|{column}"
    row["coverage"] = float(pos[candidate].mean()) if candidate in pos else float("nan")
    row["scored"] = float((pos[column] > 0).mean())
    row |= pair_metrics(pos[column].to_numpy(), neg[column].to_numpy(), n_boot, seed)
    if negatives == "hard":
        ranked = pd.concat([pos.assign(label=True), neg.assign(label=False)])
        ranked = ranked.rename(columns={column: "score"})
        row |= person_metrics(per_person(ranked, ks), n_boot, seed)
    return row
