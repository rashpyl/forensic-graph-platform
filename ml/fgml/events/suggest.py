"""Batch job: train the event-link model on a database and store its suggestions there.

Run against the application's database (or a generated one)::

    python -m fgml.events.suggest --database forensic

It trains the model on the recorded event links (:func:`fgml.events.model.train`), scores
every candidate pair whose events are not in one case yet (joined by recorded links,
directly or through other events), keeps for each event its
:data:`KEEP_PER_EVENT` best pairs with probability ≥ :data:`MIN_PROBABILITY`, and in one
transaction adds a row to ``event_link_model_runs`` and replaces the contents of
``event_link_suggestions``. The application shows at most 5 per event from 0.3 up and
leaves out pairs linked or dismissed since the run, so the stored margin keeps the list
full after a few confirmations. Suggestions are hypotheses, never facts: nothing here
writes to ``event_links``.

The tables are created by the application's migrations; this job only fills them.
"""

from __future__ import annotations

import argparse
import json
import os
import time
from datetime import UTC, datetime

import numpy as np
import pandas as pd
import psycopg

from fgml.data.synthetic import DEFAULT_DSN
from fgml.events import candidates as C
from fgml.events import data as D
from fgml.events import evaluation as E
from fgml.events import model as M
from fgml.events.explain import explain
from fgml.events.features import RARE_DF, pair_types
from fgml.events.text import TextIndex

KEEP_PER_EVENT = 10
MIN_PROBABILITY = 0.2
MODEL_VERSION = "event-links-lr-1"
#: Below this many recorded links the model is not trained and nothing is stored.
MIN_TRAINING_LINKS = 20


def linked_case(links: set[D.Pair]) -> dict[str, str]:
    """For every linked event, a representative of its case: the events joined to it by
    recorded links, directly or through other events. A pair in one case is not suggested —
    the analyst already sees it in the case — just as person pairs that already offended
    together are not suggested."""
    parent: dict[str, str] = {}

    def find(x: str) -> str:
        parent.setdefault(x, x)
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x

    for a, b in links:
        parent[find(a)] = find(b)
    return {e: find(e) for e in parent}


def compute(data: D.EventData, seed: int = 0) -> tuple[pd.DataFrame, M.EventLinkModel, int]:
    """The suggestions to store (a, b, probability, explanation) and the model."""
    text = TextIndex(data.events["description"].tolist())
    cand = C.candidates(data, text)
    model = M.train(data, text, cand, seed)
    case = linked_case(data.links)
    unlinked = cand[[case.get(a, a) != case.get(b, b) for a, b in zip(cand["a"], cand["b"])]][["a", "b"]].reset_index(drop=True)
    x = model.features(data, text, unlinked)
    probability = model.score(x)

    order = E.ranked(unlinked, probability)
    kept = order[(order["rank"] < KEEP_PER_EVENT) & (order["score"] >= MIN_PROBABILITY)]
    keep = {D.pair(a, b) for a, b in zip(kept["event"], kept["other"])}
    mask = np.array([k in keep for k in zip(unlinked["a"], unlinked["b"])])
    chosen = unlinked[mask].reset_index(drop=True)
    xs, ps = x[mask].reset_index(drop=True), probability[mask]
    parts = model.contributions(xs)
    names = pair_types(data, chosen)

    # Words shown to the analyst: rarer than 2 % of the descriptions (a car model qualifies,
    # "victim" or "reported" do not); the model's own feature counts only rarer words.
    explain_max_df = max(RARE_DF, int(0.02 * len(data.events)))
    explanations = []
    for i, (a, b) in enumerate(zip(chosen["a"], chosen["b"])):
        words = text.shared_terms(data.index[a], data.index[b], max_df=explain_max_df)
        explanations.append(
            json.dumps({"factors": explain(parts.iloc[i], xs.iloc[i], names[i], words), "sharedWords": words})
        )
    chosen["probability"] = np.round(ps, 4)
    chosen["explanation"] = explanations
    return chosen, model, len(cand)


def store(conn: psycopg.Connection, suggestions: pd.DataFrame, model: M.EventLinkModel, candidates: int) -> int:
    with conn.transaction():
        run_id = conn.execute(
            "insert into event_link_model_runs (computed_at, model_version, training_positives, training_negatives, "
            "candidates, suggestions, coefficients) values (%s, %s, %s, %s, %s, %s, %s::jsonb) returning id",
            (
                datetime.now(UTC),
                MODEL_VERSION,
                model.n_pos,
                model.n_neg,
                candidates,
                len(suggestions),
                json.dumps({k: round(float(v), 4) for k, v in model.coefficients().items()}),
            ),
        ).fetchone()[0]
        conn.execute("delete from event_link_suggestions")
        with conn.cursor().copy(
            "copy event_link_suggestions (event_a_id, event_b_id, probability, explanation, model_run_id) from stdin"
        ) as copy:
            for row in suggestions.itertuples(index=False):
                copy.write_row((row.a, row.b, float(row.probability), row.explanation, run_id))
    return run_id


def run(database: str, dsn: str) -> str:
    """Compute and store; returns the line to print."""
    start = time.time()
    data = D.load(database, dsn=dsn)  # a registered ground truth is read but not used
    if len(data.links) < MIN_TRAINING_LINKS:
        raise ValueError(f"Only {len(data.links)} recorded event links; at least {MIN_TRAINING_LINKS} are needed to train.")
    suggestions, model, candidates = compute(data)
    with psycopg.connect(f"{dsn} dbname={database}") as conn:
        run_id = store(conn, suggestions, model, candidates)
    return (
        f"Run {run_id}: {len(data.events)} events, {candidates} candidate pairs, trained on {model.n_pos} links and "
        f"{model.n_neg} other pairs, {len(suggestions)} suggestions stored in {time.time() - start:.1f} s."
    )


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--database", required=True)
    parser.add_argument("--dsn", default=os.environ.get("FG_ML_DSN", DEFAULT_DSN), help="connection without dbname")
    args = parser.parse_args()
    try:
        print(run(args.database, args.dsn))
    except ValueError as e:
        raise SystemExit(str(e)) from e


if __name__ == "__main__":
    main()
