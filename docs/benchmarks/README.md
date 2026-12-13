# Graph query benchmarks

Measurements of the graph endpoints for the evaluation chapter of the thesis.
Each `graph-YYYY-MM-DD.md` is one run of `backend/tools/ForensicGraph.Benchmark`;
the `.csv` next to it has one row per request.

## What is measured

- Three databases filled by `ForensicGraph.DataGenerator` with seed 42:
  1 000, 10 000 and 50 000 events.
- **Neighbourhood** (`limit = 150`, depth 1, 2 and 3) from 100 random events,
  persons and locations, and separately from the 10 nodes of each type with the
  most neighbours (hubs).
- **Shortest path** (`maxDepth = 4`) between 100 random pairs, which mostly
  have no path, so the search runs to the end, and 100 connected pairs, whose
  target is 2 to 4 edges from the start.
- The tool calls `GraphService` with the real `GraphRepository`, without HTTP,
  after 10 warm-up runs, so the numbers are the database and the service, not
  the network. The cache is warm.
- p50, p95 and max are nearest-rank percentiles. Requests that hit the 5 s
  query limit are counted as timeouts and left out of the percentiles.
- On the largest dataset, `EXPLAIN (ANALYZE, BUFFERS)` of the walk from a
  typical start node (median walk time) at each depth shows which indexes are
  used.
- **Recursive CTE vs. BFS by levels.** Every neighbourhood is computed twice:
  - with the application's walk, one recursive CTE over `graph_edges`;
  - with `LevelWalkRepository`: breadth-first search in C#, one
    `src_id = ANY(@frontier)` query per level, stopping as soon as the limit is
    reached.

  The tool checks that both return the same nodes in the same order.

## How to reproduce

From the repository root, with the `docker-compose` PostgreSQL running:

```bash
C="Host=localhost;Port=5433;Username=forensic;Password=forensic;Database="

# 1. Three empty databases, filled with seed 42
for spec in 1k:1000 10k:10000 50k:50000; do
  name=${spec%%:*}; events=${spec##*:}
  docker exec forensic-graph-postgres createdb -U forensic fg_bench_$name
  dotnet run -c Release --project backend/tools/ForensicGraph.DataGenerator -- \
    --connection "${C}fg_bench_$name" --events $events --seed 42 --truth /tmp/truth-$name.json
done

# 2. Measure; writes docs/benchmarks/graph-<date>.md and .csv
dotnet run -c Release --project backend/tools/ForensicGraph.Benchmark -- \
  --dataset "1k=${C}fg_bench_1k" --dataset "10k=${C}fg_bench_10k" --dataset "50k=${C}fg_bench_50k"
```

Other options:

| Option | Default | Meaning |
|---|---|---|
| `--samples` | 100 | start nodes per type and pairs per path set |
| `--seed` | 42 | seed for choosing the nodes |
| `--warmup` | 10 | runs before measuring |
| `--out` | `docs/benchmarks` | report directory |

The run takes under a minute.

Absolute numbers depend on the machine. In the committed runs PostgreSQL runs
in Docker Desktop, in a Linux VM on the same laptop, so every query also pays a
round trip into the VM. A neighbourhood request sends nine queries:

- existence check;
- walk;
- node data (3 queries);
- edges (3 queries);
- neighbour counts.

This is why the whole request takes about 4–6 ms while the walk alone takes
about 1 ms.

## Results of graph-2026-12-12

**Typical requests.**
- At 50 000 events a random start node is answered in 6.2 ms at p50 and
  12.4 ms at p95 at depth 3, the whole request.
- Depth 1 and 2 stay under 8 ms at p95 on all three sizes.
- The time barely grows with the data: from 1 000 to 50 000 events the depth 3
  p95 goes from 8.8 to 12.4 ms. Every step is an index lookup, so the cost
  depends on the size of the neighbourhood, not of the database.
- The plans show only index scans on `event_persons`, `event_links`,
  `crime_events` and `person_associations`. The walk itself executes in under
  0.2 ms.

**Hubs.**
- At 50 000 events: 20.4 ms at p95 at depth 3.
- 97 % of these answers are cut at the 150-node limit.
- The limit, the depth cap of 3 and the 5 s timeout keep such requests bounded;
  no request in any run timed out.

**Path search.**
- Connected pairs: 7.4 ms at p95.
- Random pairs mostly have no path within 4 edges, so the search runs to the
  end, and still take 4.1 ms at p95.

**CTE vs. levels.** The two walks return identical results in every
comparison. The difference is in the walk time (at 50 000 events):

| Starts | Depth | CTE p50 / p95 | Levels p50 / p95 |
|---|---:|---:|---:|
| random | 2 | 0.9 / 1.2 ms | 1.4 / 1.8 ms |
| random | 3 | 1.1 / 2.4 ms | 2.3 / 4.4 ms |
| hubs | 3 | 6.0 / 10.3 ms | 4.2 / 5.5 ms |

- The CTE is one round trip, the level walk one per level, so for typical nodes
  the CTE is about twice as fast.
- The level walk wins only on hubs at depth 3. It stops once 150 nodes are
  found, while the CTE first enumerates the whole three-step neighbourhood
  (about 2 300 nodes for the largest hub) and only then applies `LIMIT`.
- Both are far below anything a user would notice. The application keeps the
  CTE: it is one query and faster for almost every request. The level walk
  would be the better choice if hubs became much larger; it is already written
  and tested (`LevelWalkRepository`).

## Earlier experiments

Measured while the graph queries were designed, on an earlier synthetic
dataset (50 000 events, 75 000 persons) with much heavier hubs: the largest
reached 53 000 nodes within three steps. The data was made before the
generator existed, so these numbers cannot be reproduced with the tool. They
are kept because they explain the design.

| Variant | Result |
|---|---|
| `graph_edges` view with `GROUP BY` and `WHERE` in the branches (first design) | sequential scans on every step: about 550 ms at depth 3 |
| Without `GROUP BY`, still with `WHERE location_id IS NOT NULL` | sequential scans: 4.3 s at depth 3 from an event |
| Final view (plain `UNION ALL` branches, `dst_id IS NOT NULL` in the walk) | index scans: 3.5 ms from a person, 8 ms from an event, 224 ms from the worst hub (53 000 nodes) |
| Path: recursive CTE carrying the path as an array | over 20 s on hubs |
| Path: recursive CTE with a distance per node | up to 5 s |
| Path: bidirectional BFS in C#, one query per level (current) | 6–17 ms |

PostgreSQL pushes the walk's `src_id = …` condition into the branches of a
`UNION ALL` view only when the branches have no `WHERE` and no `GROUP BY`;
any of them makes it scan the whole tables on every recursion step. The
depth-3 walk from an event therefore went from 4.3 s to 8 ms once the
branches were plain.

A recursive CTE cannot remember which nodes it has already visited across
branches, so on hubs it expands the same nodes many times. The path search
therefore uses BFS in C#. The neighbourhood walk keeps the CTE, because its
depth is capped at 3 and its `UNION` removes repeated (node, depth) rows.
