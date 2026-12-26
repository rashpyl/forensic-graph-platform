import subprocess
import sys
from pathlib import Path

import numpy as np
import pandas as pd
import pytest
from sklearn.metrics import average_precision_score, roc_auc_score

from fgml.data import synthetic
from fgml.data.synthetic import Dataset, GroundTruth, Role
from fgml.graphs import Variant, build, recorded_pairs
from fgml.metrics import average_precision, pair_metrics, per_person, person_metrics, roc_auc
from fgml.splits import Split, future_links, missing_links, random_pairs

END = pd.Timestamp("2026-12-01T00:00:00Z")
EARLY = pd.Timestamp("2026-03-01T00:00:00Z")
LATE = pd.Timestamp("2026-11-01T00:00:00Z")  # after PeriodEnd - 120 days


def _toy() -> Dataset:
    events = pd.DataFrame(
        [("e1", EARLY, EARLY, None, "Brno"), ("e2", EARLY, EARLY, None, "Brno"), ("e3", LATE, LATE, None, "Brno")],
        columns=["event_id", "occurred_at", "created_at", "location_id", "city"],
    )
    participations = pd.DataFrame(
        [
            ("e1", "a", int(Role.SUSPECT), EARLY),
            ("e1", "b", int(Role.PERPETRATOR), EARLY),
            ("e2", "c", int(Role.VICTIM), EARLY),
            ("e2", "d", int(Role.SUSPECT), EARLY),
            ("e3", "x", int(Role.SUSPECT), LATE),
            ("e3", "a", int(Role.SUSPECT), LATE),
        ],
        columns=["event_id", "person_id", "role", "created_at"],
    )
    associations = pd.DataFrame(
        [("a", "c", 3, 3, EARLY), ("b", "d", 3, 3, LATE), ("a", "x", 4, 3, LATE)],
        columns=["person_a", "person_b", "type", "confidence", "created_at"],
    )
    truth = GroundTruth(
        seed=1,
        events=3,
        period_start=END - pd.Timedelta(days=730),
        period_end=END,
        hidden=pd.DataFrame(
            [("a", "b", 1, "accomplice", "unrecorded", EARLY), ("c", "d", 1, "friend", "unrecorded", EARLY),
             ("b", "c", 1, "friend", "lateJoiner", None)],
            columns=["person_a", "person_b", "crew_id", "type", "reason", "first_seen_together"],
        ),
        noise=pd.DataFrame([("b", "d", "friend")], columns=["person_a", "person_b", "type"]),
        crew_members=pd.DataFrame(columns=["crew_id", "city", "person_id", "joined_at"]),
        officers=frozenset(),
    )
    links = pd.DataFrame(columns=["from_event", "to_event", "created_at"])
    return Dataset("toy", events, participations, associations, links, truth)


def test_missing_links_hard_group_and_no_leak():
    split = missing_links(_toy())

    assert split.positives == {("a", "b"), ("c", "d")}
    assert split.groups["hard"] == {("c", "d")}  # c was a victim, not an offender
    assert split.ignored == {("b", "c")}
    for variant in Variant:
        assert not split.positives & recorded_pairs(build(split.train, variant))


def test_future_links_see_nothing_after_the_cutoff():
    split = future_links(_toy())

    assert split.cutoff == END - pd.Timedelta(days=120)
    for frame in (split.train.events, split.train.participations, split.train.associations):
        assert (frame["created_at"] <= split.cutoff).all()
    assert split.positives == {("b", "d")}
    assert split.invisible == 1  # x appears only after the cutoff
    assert split.groups["noise"] == {("b", "d")} and not split.groups["crew"]
    for variant in Variant:
        graph = build(split.train, variant)
        assert "x" not in graph
        assert not split.positives & recorded_pairs(graph)


def test_split_rejects_a_recorded_positive():
    data = _toy()
    with pytest.raises(ValueError, match="recorded"):
        Split("missing", "toy", data, frozenset({("a", "c")}), {}, frozenset(), 0)


def test_random_pairs_are_deterministic_and_skip_excluded():
    persons = [f"p{i}" for i in range(30)]
    excluded = {("p0", "p1"), ("p2", "p3")}

    first = random_pairs(persons, 100, excluded, seed=7)

    assert first == random_pairs(persons, 100, excluded, seed=7)
    assert len(first) == 100 and not first & excluded
    assert all(a < b for a, b in first)


def test_auc_and_ap_match_scikit_learn_with_ties():
    rng = np.random.default_rng(1)
    pos = rng.integers(0, 6, 40).astype(float)
    neg = rng.integers(0, 4, 300).astype(float)
    labels = np.r_[np.ones(40), np.zeros(300)]

    assert roc_auc(pos, neg) == pytest.approx(roc_auc_score(labels, np.r_[pos, neg]))
    assert average_precision(pos, neg) == pytest.approx(average_precision_score(labels, np.r_[pos, neg]))


def test_precision_and_recall_at_k_on_a_toy_ranking():
    rows = pd.DataFrame(
        [
            ("a", "b", True, 3.0, 0.1),
            ("a", "c", False, 5.0, 0.2),
            ("a", "d", True, 1.0, 0.3),
            ("a", "e", True, 0.0, 0.4),  # not suggested: score 0
            ("f", "g", False, 2.0, 0.5),  # no positive for f or g
        ],
        columns=["person_a", "person_b", "label", "score", "key"],
    )

    table = per_person(rows, ks=(1, 2, 3))

    # a: c(-), b(+), d(+); 3 positives. b, d, e: their one positive.
    # Columns: mrr, p@1, r@1, p@2, r@2, p@3, r@3.
    assert table.loc["a"].tolist() == pytest.approx([1 / 2, 0, 0, 1 / 2, 1 / 3, 2 / 3, 2 / 3])
    assert table.loc["b"].tolist() == pytest.approx([1, 1, 1, 1 / 2, 1, 1 / 3, 1])
    assert table.loc["e"].tolist() == pytest.approx([0, 0, 0, 0, 0, 0, 0])
    assert list(table.index) == ["a", "b", "d", "e"]


def test_stratified_bootstrap_matches_resampling_pairs_one_by_one():
    rng = np.random.default_rng(5)
    pos = rng.integers(0, 8, 60).astype(float)
    neg = rng.integers(0, 5, 2000).astype(float)

    fast = pair_metrics(pos, neg, 4000, seed=1)

    boot = np.random.default_rng(2)
    aucs, aps = [], []
    for _ in range(4000):
        p, n = boot.choice(pos, len(pos)), boot.choice(neg, len(neg))
        aucs.append(roc_auc(p, n))
        aps.append(average_precision(p, n))
    for name, samples in (("roc_auc", aucs), ("ap", aps)):
        lo, hi = np.percentile(samples, [2.5, 97.5])
        assert fast[f"{name}_lo"] == pytest.approx(lo, abs=0.01)
        assert fast[f"{name}_hi"] == pytest.approx(hi, abs=0.01)


def test_bootstrap_is_deterministic_for_a_seed():
    rng = np.random.default_rng(2)
    pos, neg = rng.normal(1, 1, 50), rng.normal(0, 1, 500)
    table = pd.DataFrame({"p@1": rng.random(40)})

    assert pair_metrics(pos, neg, 200, seed=3) == pair_metrics(pos, neg, 200, seed=3)
    assert person_metrics(table, 200, seed=3) == person_metrics(table, 200, seed=3)
    assert pair_metrics(pos, neg, 200, seed=3) != pair_metrics(pos, neg, 200, seed=4)


@pytest.mark.db
def test_run_all_quick_gives_identical_csv(tmp_path):
    try:
        synthetic.load("fg_bench_1k")
    except Exception as error:  # no database or no ground truth file on this machine
        pytest.skip(f"fg_bench_1k is not available: {error}")

    script = Path(__file__).resolve().parents[1] / "experiments" / "run_all.py"
    for name in ("a", "b"):
        subprocess.run([sys.executable, str(script), "--quick", "--n-boot", "20", "--out", str(tmp_path / name)],
                       check=True, capture_output=True)

    for csv in sorted(p.name for p in (tmp_path / "a").glob("*.csv")):
        assert (tmp_path / "a" / csv).read_bytes() == (tmp_path / "b" / csv).read_bytes(), csv
