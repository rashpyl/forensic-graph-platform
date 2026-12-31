# ML experiments: hidden links between persons and between events

Link prediction for the Forensic Graph Platform: for a pair of persons, how likely is
an association that is not recorded yet; for a person, a short ranked list of
candidates ("Possible associations"). For a pair of **events** that share no person,
how likely is it that they belong together ("Possibly related events", see
[Event links](#event-links)). The system suggests, the analyst decides.

For a **case** of linked events, will there be another event, and what, when and where
("Possible next event", see [Forecast](#forecast-of-the-next-event)).

This folder holds the experiments (chapter 7 of the thesis) and the `fgml` package. The
application's batch jobs (`fgml.run_all`) use the same package.

## Problem statement

The observed graph contains persons, events (with roles), places and the
associations recorded by analysts (`person_associations`). Two tasks:

| Task | Graph used | Positives | Data |
|---|---|---|---|
| **Missing links** | everything in the database | crew associations never recorded (`hiddenAssociations`, reason `unrecorded`) | synthetic |
| **Future links** | what was known at time T | associations recorded after T | synthetic, CAVIAR |

- **Synthetic future links.** T = `PeriodEnd − 120 days`. The graph contains only
  what had been entered by T: events, participations and associations with
  `created_at ≤ T` (`Dataset.as_of`). Positives are associations with
  `created_at > T` whose two persons are both visible at T.
- **Late joiners** (reason `lateJoiner`) join a crew 30–120 days before the end, so
  at T = −120 days none of them is visible yet. They are an optional extra experiment
  at T = −60 days, reported on a separate line.
- **CAVIAR future links.** Sliding window: graph = phases 1..t, positives = pairs
  first linked in phase t+1 whose two persons both appear in 1..t; t = 3..10. Phases
  are small, so the results are pooled over all windows, with bootstrap intervals.
  Pairs with a newcomer of phase t+1 are counted as invisible; pairs first linked later
  than t+1 are negatives of window t. Methods: CN, AA, Jaccard, PA and a *reduced* logistic
  regression (structural features and call counts only: CAVIAR has no roles, places
  or times, and co-occurrence does not apply).
- **CAVIAR hidden contacts.** All phases merged into one graph, a random 30 % or 50 % of
  the contacts removed (20 runs each), positives = the removed contacts, negatives = all
  pairs without a contact. Same methods and settings as for the future links.
- Only pairs whose two persons are in the training graph are evaluated. The number of
  pairs left out this way is reported.
- Recorded associations are the observed graph, never test labels. Noise associations
  (`noiseAssociations`) are only used to explain errors.

## Setup

Python 3.12 (macOS arm64; all packages install from wheels, nothing is compiled):

```bash
cd ml
python3.12 -m venv .venv
.venv/bin/pip install -r requirements.lock
.venv/bin/pip install --no-deps -e .
.venv/bin/python -m pytest
```

`pyproject.toml` lists the direct dependencies and `requirements.lock` pins the whole
environment. The tests that read `fg_bench_1k` are skipped when the database is not
reachable.

## Running the experiments

```bash
.venv/bin/python experiments/run_all.py           # 3 × 10k + CAVIAR, 1000 resamples, ~4–7 min
.venv/bin/python experiments/run_all.py --quick   # fg_bench_1k, 100 resamples, ~10 s
```

The full report with every table and its discussion is
[`docs/ml/experiments-2026-12-26.md`](../docs/ml/experiments-2026-12-26.md). To
reproduce all of it, run in this order:

```bash
.venv/bin/python experiments/tune_node2vec.py     # p, q of Node2Vec on fg_bench_1k (dev set), ~1 min
.venv/bin/python experiments/run_all.py           # main results, CAVIAR
.venv/bin/python experiments/sensitivity.py       # recorded share, structure vs CAVIAR
.venv/bin/python experiments/caviar_hidden.py     # hidden contacts on CAVIAR, ~20 s
.venv/bin/python experiments/officers.py          # with / without officers (hubs), ~2.5 min
.venv/bin/python experiments/figures.py           # docs/ml/figures/*.png
```

The methods are co-occurrence, CN, AA and PA on G-assoc, G-co and G-co-offend, the
logistic regression (LR, and LR trained on all recorded associations as a negative
result) and Node2Vec + LR on G-co-offend (`fgml/embeddings.py`, for comparison only;
its p and q come from `tune_node2vec.py` and are set in `fgml.evaluation.N2V_PARAMS`).

The application shows suggestions computed in C# with the same rule (Adamic–Adar on
G-co-offend, `docs/DEVELOPER_GUIDE.md` §3.13). To check that both give the same
result, start the API against a generator database and run:

```bash
.venv/bin/python -m experiments.check_app_suggestions --database fg_bench_10k \
    --api http://localhost:8080 --password <demo password>
```

It compares the suggestions of 200 random persons with `fgml` and prints the number of
mismatches and the response times.

Sensitivity to the share of recorded crew associations, and the comparison of the
graphs' structure with CAVIAR:

```bash
.venv/bin/python experiments/sensitivity.py       # 4 × 10k, 1000 resamples, ~3 min
```

It writes `results/sensitivity.csv` (one row per share, task, group and method, hard
negatives), `results/structure.csv` (nodes, degrees, clustering and components of the
non-isolated part of each person graph, and of CAVIAR with all phases merged) and the
figure `docs/ml/figures/sensitivity.png`.

Results go to `results/link_prediction.csv`, one row per dataset (or `pooled` = the three
seeds together), task, group, kind of negatives, method and graph, and to
`results/lr_coefficients.csv` (standardised coefficients of the logistic regression).
If the CAVIAR files are present, the same run writes `results/caviar.csv` (rows per
window `t3`…`t10` and `pooled`), `results/caviar_windows.csv` (window sizes) and
`results/caviar_coefficients.csv`. Same arguments give the same files byte for byte.

## Event links

Events that belong together although they share no person: a stolen car used for a
burglary and caught speeding, a courier's car ticketed abroad, one stalker behind
several complaints, a stolen item offered for sale, victims of one skimmed ATM. The
generator writes such chains and decoys with `--event-chains` (its README). Databases:

```bash
for args in "fg_ev_10k 42" "fg_ev_10k_s43 43" "fg_ev_10k_s44 44"; do set -- $args
  dotnet run --project backend/tools/ForensicGraph.DataGenerator -- --connection \
    "Host=localhost;Port=5433;Database=$1;Username=forensic;Password=forensic" \
    --events 10000 --seed $2 --event-chains --wipe; done
# sensitivity: fewer recorded chain links (default 0.5)
for share in 0.3 0.1; do dotnet run --project backend/tools/ForensicGraph.DataGenerator -- --connection \
    "Host=localhost;Port=5433;Database=fg_ev_10k_l0${share#0.};Username=forensic;Password=forensic" \
    --events 10000 --seed 42 --event-chains --event-link-recorded-share $share --wipe; done

.venv/bin/python -m experiments.event_links     # about two minutes
```

- **Candidates** (`fgml/events/candidates.py`): pairs at most 5 km and 3 days apart; of the
  same type at most 1 km and 60 days apart; or among the 10 most similar descriptions of
  the same type or the 10 of other types (TF-IDF, whole period, any distance).
- **Features** (`fgml/events/features.py`): distance, time apart, same place, shared
  persons, description similarity (overall, across types, rare shared words), time of
  day, weekday, same type, an expert rule (burglary or robbery followed by a traffic
  offence within 3 km and 30 minutes), and per ordered type pair an indicator and its
  products with distance and time.
- **Model** (`fgml/events/model.py`): logistic regression trained on the recorded event
  links that are candidates, 10 negatives per positive, 5-fold cross-fitting;
  explanations from standardised contributions, grouped (distance, time apart, type
  pair, description, …).
- **Evaluation** (`fgml/events/evaluation.py`): inside a chain or series, the recorded
  links split the events into cases; a pair joining two cases is a positive. Pair-level
  AP and ROC-AUC, case-level recall@1/@5, and the suggestions as the application shows
  them (best 5 per event with probability ≥ 0.3): their precision, the cases they join,
  and how many decoy events get one. Baselines: distance, time, text or the rule alone;
  the model without the description.

Results: `results/event_links.csv`, `results/event_links_shown.csv`,
`results/event_link_coefficients.csv`, `results/event_link_candidates.csv`.

**Reliability of the shown probability** (`python -m experiments.event_link_reliability`,
`results/event_link_reliability.csv`): the batch job's suggestions on the three seeds, cut
as the application shows them; a pair is correct if both events are in one chain or
series. The model is overconfident because of the 1:10 negative sampling, so the
application calls the number a *model estimate*. Regularisation `alpha` 10 and 100 did
not make it calibrated and lowered AP; `alpha` stays 1.

### Batch job for the application

```bash
export FG_ML_DSN="host=localhost port=5433 user=forensic password=forensic"
.venv/bin/python -m fgml.events.suggest --database forensic
```

Trains the model on all recorded event links of the database, scores the candidate
pairs whose events are not in one case yet (joined by recorded links, directly or
through other events), and replaces `event_link_suggestions` with the 10 best pairs per
event from probability 0.2, with a row in `event_link_model_runs`. The tables come from
the application's migrations. Run it again after new events or links are recorded.

## Forecast of the next event

How does a case go on? A *case* is a group of at least 2 events joined by recorded event
links. The model learns from the history of all cases (`fgml/forecast/`):

- **Whether:** logistic regression on weekly snapshots of every case gives the probability of
  another event within 7 and 30 days. Features: time since the last event, average interval,
  number of events, events in the last 30 days, distance between the places, type.
- **What and when:** the case's own habit (its types, hours, weekdays) mixed with what is usual
  after such an event. The weight of the mixture and the smoothing of the hours are learned
  by maximum likelihood per type of the last event. Hours are local (Europe/Prague), so a
  habit survives the change to summer time.
- **Where:** a conditional logit ranks the places the case has used by visits and recency; the
  radius holds 80 % of the next events of similar cases.

```bash
.venv/bin/python -m fgml.forecast.job --database fg_ev_10k --as-of 2026-02-27
.venv/bin/python -m fgml.run_all --database forensic        # suggestions and forecasts
.venv/bin/python -m experiments.forecast                     # about 1 min
.venv/bin/python -m experiments.forecast --links all
```

How the run time grows (generator with `--event-chains`, seed 42, both jobs, virtual
machine with two cores, 30.12.2026):

| Events | Candidate pairs | Suggestions | Forecast | Whole command | Peak memory |
|---:|---:|---:|---:|---:|---:|
| 11 459 (`--events 10000`) | 221 434 | 9.6 s | 2.7 s | 14.5 s | 0.4 GB |
| 57 344 (`--events 50000`) | 1 961 590 | 129.3 s | 14.1 s | 144.7 s | 2.4 GB |

**Check forward in time** (`experiments/forecast.py`): trained on everything up to a cut-off,
checked on what follows, for cut-offs at 50, 60, 70, 80 and 90 % of the two years, seeds
42-44. The model learns from recorded links; what really followed comes from the ground
truth. Average precision (AP) with 95 % bootstrap intervals over cases, for *active* cases
(last event at most 30 days ago; 37 % of them went on within 30 days):

| Another event within | Model | Most recent first | Largest first |
|---|---|---|---|
| 7 days | 0.524 [0.469-0.576] | 0.265 | 0.301 |
| 30 days | 0.736 [0.700-0.769] | 0.516 | 0.432 |
| 30 days, all links recorded | 0.872 [0.852-0.889] | 0.598 | 0.396 |

Given that there is a next event (676 events, recorded links):

| Hit | All | Stalking | Baseline (all / stalking) |
|---|---|---|---|
| Hour among the 3 most likely | 0.383 | 0.724 | case's own hours 0.371 / 0.693 |
| Weekday among the 2 most likely | 0.359 | 0.280 | case's own days 0.330 / 0.352 |
| Within 500 m of the best place | 0.623 | 0.303 | most visited place 0.624 / 0.307 |
| Within 500 m of one of the 3 best | 0.772 | 0.617 | - |
| Within the learned radius (target 0.8) | 0.837 | 0.782 | - |

What this shows, and what not:

- *Whether* is where learning helps: clearly better than the simple rules.
- *Hours* are predictable for stalking, where the offender has a rhythm. The gain over simply
  counting the case's own hours is small and within the intervals. For the other cases the
  hours are close to chance (3 of 24 is 0.125).
- *Weekdays* are only a little above chance (2 of 7 is 0.286), and that comes from the crew
  series (0.435); for stalking they are at chance.
- *Places:* the learned ranking is no better than taking the most visited place.
- *Type* is nearly always the type of the last event (0.993 against 0.991 for that rule).
- **Probabilities:** with half of the chain links recorded they are too low (estimated 30 %,
  happened in 64 %), because continuations that nobody linked count as "no". With all links
  recorded they are close (estimated 90 %, happened in 89 %).
- All of it holds for generated data, whose regularities the generator put there. How
  predictable real cases are is not known from this experiment.

Results: `results/forecast_whether*.csv`, `forecast_reliability*.csv`, `forecast_details*.csv`
(`_all_links`: every true link recorded).

## Data

Nothing in `data/` is committed (`.gitignore`).

### Synthetic datasets

Generated by `backend/tools/ForensicGraph.DataGenerator` (see its README) into the
PostgreSQL container of `docker compose` (`localhost:5433`). The ground truth goes to
`data/synthetic/`.

| Database | Events | Seed | Use |
|---|---|---|---|
| `fg_bench_1k` | 1 000 | 42 | development only |
| `fg_bench_10k` | 10 000 | 42 | main results |
| `fg_ml_10k_s43`, `fg_ml_10k_s44` | 10 000 | 43, 44 | stability across seeds |
| `fg_ml_10k_s42_nooff` | 10 000 | 42, `--no-officers` | effect of hubs |

| `fg_ml_10k_rs05`, `rs03`, `rs01` | 10 000 | 42, `--recorded-share` 0.5 / 0.3 / 0.1 | sensitivity |

`fg_bench_*` also serve the graph benchmarks and must not be regenerated. The ML
databases are created with the generator (run from the repository root):

```bash
C="Host=localhost;Port=5433;Username=forensic;Password=forensic"
G="dotnet run --project backend/tools/ForensicGraph.DataGenerator -c Release --"
$G --connection "$C;Database=fg_ml_10k_s43" --events 10000 --seed 43
$G --connection "$C;Database=fg_ml_10k_s44" --events 10000 --seed 44
$G --connection "$C;Database=fg_ml_10k_s42_nooff" --events 10000 --seed 42 --no-officers
for s in 0.5 0.3 0.1; do
  $G --connection "$C;Database=fg_ml_10k_rs${s/./}" --events 10000 --seed 42 --recorded-share $s
done
```

The `rs` databases differ from `fg_bench_10k` only in which crew associations are
recorded (a subset at a lower share); everything else is identical.

To remove the ML databases (not `fg_bench_*`):

```bash
for db in fg_ml_10k_s43 fg_ml_10k_s44 fg_ml_10k_s42_nooff fg_ml_10k_rs05 fg_ml_10k_rs03 fg_ml_10k_rs01; do
  docker exec forensic-graph-postgres dropdb -U forensic --if-exists $db
done
```

`fg_ml_10k_s42_nooff` is identical to `fg_bench_10k` except for the officers'
participations (checked: events, associations, other participations and ground truth
match).

`python -m fgml.data.synthetic <database>` prints the sizes of a dataset. The
connection can be changed with `FG_ML_DSN` (libpq format, without `dbname`).

### CAVIAR

The phone-tap network of a Montreal drug-trafficking investigation, 11 phases of about
two months each; arcs are intercepted calls (directed, weighted by the number of calls).

- **Source:** UCINET "Covert Networks" collection,
  <https://sites.google.com/site/ucinetsoftware/datasets/covert-networks/caviar>
  (files from the Google Drive folder linked on that page).
- **Citation:** Morselli, C. (2009). *Inside Criminal Networks*. Springer.
  Appendix, pp. 173–186.
- **Licence:** not stated. The files are not committed; download them by hand into
  `data/caviar/` (`Caviar CSV_v2/CAVIAR1.csv` … `CAVIAR11.csv`; the UCINET binaries in
  `Caviar_v2/` are not needed).

**Data limitation.** The CSV files are identical to the UCINET binaries, but the sum of
the 11 phase matrices does not equal the full matrix `CAVIAR_FULL`: 3 612 calls vs
3 546, 196 directed cells differ. As undirected pairs, 185 are in both, 29 appear only
in the phases and 20 only in the full matrix (39 of these 49 with 1–2 calls); actors 57,
60 and 110 appear only in the full matrix. Phase 7 lists actor 9 twice; the second copy
only receives one call from actor 3, who also calls the first copy, so the two are
merged. The experiments use the 11 phases as the source of truth and ignore the full
matrix.

## Layout

```
fgml/data/synthetic.py   database tables + ground truth -> pandas; Dataset.as_of(T)
fgml/data/caviar.py      CAVIAR phases -> undirected graphs with call counts
fgml/caviar_eval.py      CAVIAR sliding windows, pair tables, reduced logistic regression
fgml/graphs.py           graph variants G-assoc / G-co / G-co-offend
fgml/candidates.py       candidate pairs (distance 2 + offender co-participation)
fgml/scores.py           co-occurrence, CN, AA, Jaccard, PA; explanation by common neighbours
fgml/features.py         pair features for the classifier (without the pair's own edge)
fgml/classifier.py       logistic regression: training on recorded links, cross-fitting
fgml/splits.py           missing / future / late-joiner splits, random negatives
fgml/metrics.py          ROC-AUC, AP, precision@k / recall@k, bootstrap CI
fgml/evaluation.py       pair tables per split, evaluation of one method
fgml/structure.py        size, degrees, clustering, components of a person graph
fgml/embeddings.py       Node2Vec walks, skip-gram vectors, Node2Vec + LR
experiments/run_all.py   all experiments -> results/*.csv
experiments/sensitivity.py  recorded share 0.7 / 0.5 / 0.3 / 0.1, structure vs CAVIAR
experiments/caviar_hidden.py  hidden contacts on CAVIAR -> results/caviar_hidden.csv
experiments/officers.py     the same data with and without officers
experiments/tune_node2vec.py  p and q of Node2Vec on the development set
experiments/figures.py      figures of the report
experiments/check_app_suggestions.py  the application's suggestions against fgml (needs a running API)
fgml/events/data.py        events, participations, event links, chains and decoys of the truth
fgml/events/text.py        TF-IDF of descriptions, nearest descriptions, shared rare words
fgml/events/candidates.py  near / same-type-nearby / alike-description candidate pairs
fgml/events/features.py    pair features of events
fgml/events/model.py       logistic regression for event links, cross-fitting, explanations
fgml/events/evaluation.py  positives (cases joined), baselines, metrics
fgml/events/explain.py     reasons of a suggestion in words
fgml/events/suggest.py     batch job: train on a database, store suggestions for the application
fgml/forecast/cases.py     cases at a moment, snapshots and next events, built from the past only
fgml/forecast/model.py     the forecast model: whether, what, when, where
fgml/forecast/job.py       batch job: learn from a database, store a forecast per case
fgml/run_all.py            both batch jobs, as in Docker
experiments/forecast.py    forecast checked forward in time -> results/forecast_*.csv
experiments/event_links.py event-link experiments -> results/event_link*.csv
experiments/event_link_reliability.py  shown probability vs share correct -> results/event_link_reliability.csv
tests/                   pytest
results/                 raw results (.csv, committed)
```
