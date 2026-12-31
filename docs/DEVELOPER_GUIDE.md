# Developer Guide

**This document covers:** repository layout, architecture, coding
conventions, and step-by-step recipes for the most common changes.

If you are looking for how to *install* the app, see [`../README.md`](../README.md).
If you are looking for how to *use* the app, see [`USER_GUIDE.md`](./USER_GUIDE.md).

---

## 1. Repository layout

```
forensic-graph-platform/
├── backend/
│   └── src/
│       ├── ForensicGraph.Domain/         Entities, value objects, domain rules
│       ├── ForensicGraph.Application/    Use cases, DTOs, service abstractions
│       ├── ForensicGraph.Infrastructure/ EF Core DbContext, migrations, seeder
│       └── ForensicGraph.Api/            ASP.NET Core controllers, DI wiring
├── backend/tests/
│   └── ForensicGraph.Tests/              xUnit tests
├── backend/tools/
│   ├── ForensicGraph.DataGenerator/      Synthetic data generator (CLI)
│   └── ForensicGraph.Benchmark/          Graph query benchmark (CLI)
├── ml/                                   Link prediction experiments (Python, see ml/README.md)
├── data/                                 Synthetic ground truth, CAVIAR (not in git)
├── frontend/
│   └── src/
│       ├── views/                        Route-level pages
│       ├── components/                   Reusable pieces (dialogs, panels)
│       ├── stores/                       Pinia stores (one per domain area)
│       ├── services/                     HTTP clients and error helpers
│       ├── composables/                  Cross-cutting reactive helpers
│       ├── types/                        TypeScript mirrors of backend DTOs
│       └── router/                       Vue Router configuration
├── docs/                                  This directory
├── docker-compose.yml                     PostgreSQL for development
├── docker-compose.demo.yml                The whole application with demo data (§10)
└── README.md
```

---

## 2. Backend architecture

The backend follows **clean architecture** with a strict dependency
direction: outer layers reference inner layers, never the reverse.

```
Api ─────► Application ─────► Domain
 │             │
 └─► Infrastructure ─────► Application ─────► Domain
```

### 2.1 Domain
Pure C#. Entities: `Person`, `CrimeEvent` (with an `EventType`),
`EventPerson` (join with role), `EventLink`, `Location` (a place shared by
events, see §3.7) and `PersonAssociation` (person↔person relationship, see §3.8).
`GeoMath` holds the haversine distance and bounding-box helpers.
Domain exceptions: `NotFoundException`, `ConflictException`,
`DomainValidationException`.

**Guideline.** Never leak EF Core types into `Domain`.

### 2.2 Application
Use-case services (`ICrimeEventService`, `IPersonService`) and their
implementations, plus request/response DTOs. FluentValidation validators
live here.

**Guideline.** Application talks to the database via repository interfaces
(`ICrimeEventRepository`, `IPersonRepository`) declared here and
implemented in Infrastructure.

### 2.3 Infrastructure
EF Core `ForensicGraphDbContext`, entity configurations, migrations,
repository implementations, and the dev-only `DatabaseSeeder`.

**Guideline.** Any new entity needs (a) a `Domain` class, (b) an
`IEntityTypeConfiguration<T>` under `Infrastructure/Persistence/Configurations`,
(c) a repository interface in `Application` + implementation here, and
(d) a migration.

### 2.4 Api
Controllers, `Program.cs`, DI wiring, `GlobalExceptionHandler`, JSON
converters. This is the only layer that knows about HTTP.

**Guideline.** Controllers only:
- Validate input via `[ApiController]` + FluentValidation.
- Delegate to an Application service.
- Return `Ok(dto)` / `CreatedAtAction(...)` / `NoContent()`.
Domain exceptions bubble up and `GlobalExceptionHandler` maps them:

| Exception                    | HTTP status |
|------------------------------|-------------|
| `NotFoundException`          | 404         |
| `ConflictException`          | 409         |
| `DbUpdateException` with a PostgreSQL foreign-key (`23503`) or unique (`23505`) violation | 409 ("The data was changed at the same time, please try again.") |
| `ValidationFailedException`  | 400         |
| `QueryTimeoutException`      | 503 (a graph query exceeded 5 s) |
| Anything else                | 500         |

Services check foreign keys and uniqueness before saving, so the database only
reports those violations when two requests change the same rows at once — for
example two analysts associating the same pair of persons simultaneously.

**Endpoints added for places, associations and the graph:**

| Method | Path | Access | Response |
|--------|------|--------|----------|
| GET    | `/api/events?types=theft&types=fraud` | signed in | events of any of the given types; no `types` = all |
| GET    | `/api/events/map-points?from=&to=&types=` | signed in | `{ items, truncated }`: every event with coordinates as a light marker, newest first, no paging; at most 50 000 (`truncated` = more matched) |
| GET    | `/api/locations/{id}` | signed in | `LocationDto` with its events, newest first; 404 if missing |
| GET    | `/api/persons?q=&page=&pageSize=` | signed in | `PagedResult<PersonListItemDto>`: `PersonDto` plus `eventCount` (distinct events) and `lastEvent` (`id`, `title`, `address`, `occurredAt`; omitted without events), read in one query with the page |
| GET    | `/api/persons/{id}/associations` | signed in | `PersonAssociationDto[]`, strongest confidence first |
| POST   | `/api/persons/{id}/associations` | `CanEdit` | 201 + DTO; 404 unknown person, 409 self or existing pair |
| PUT    | `/api/persons/{id}/associations/{otherId}` | `CanEdit` | 200 + DTO; 409 on a stale `version` |
| DELETE | `/api/persons/{id}/associations/{otherId}` | `CanEdit` | 204; 404 if the pair is not associated |
| GET    | `/api/graph/neighborhood?node=event:{id}&depth=1&limit=150` | signed in | `GraphDto`: nodes within `depth` (1–3) edges, at most `limit` (10–300), nearest first; 400 bad input, 404 unknown node, 503 after 5 s |
| GET    | `/api/graph/path?from=person:{id}&to=event:{id}&maxDepth=4&ignorePlacesAndOfficers=false` | signed in | `GraphPathDto`: shortest path of at most `maxDepth` (1–6) edges, bidirectional BFS; `ignorePlacesAndOfficers=true` avoids locations and officer-only persons (not the ends); `found: false` if none; 400 bad input, 404 unknown node, 503 after 5 s |

`types` is a repeated query key (`types=a&types=b`), not `types[]=`.
The map loads its markers from `map-points` (the paged list stops at 200
per page); the full event is fetched only when a marker is clicked.
`LocationsController` is read-only: locations are created and removed only
by `CrimeEventService` (section 3.7). An association DTO is always seen from
the person in the URL: `otherPersonId` and `otherPersonName` describe the
other side, whichever of the two is stored as `person_a_id`.

---

## 3. Key backend conventions

### 3.1 Wire formats
- **Dates** are ISO-8601 UTC on the wire, enforced by
  `Iso8601UtcDateTimeConverter` (`ForensicGraph.Api/Serialization/`).
  Never accept "naive" datetimes.
- **Enums** are serialised camelCase strings via
  `JsonStringEnumConverter(CamelCase)`. `EventRole.Victim` becomes
  `"victim"` on the wire, `EventType.DrugOffense` becomes `"drugOffense"`.
  In the database enums are stored as their integer value, so existing
  numbers must never change.
- **Paged results** always use the shape
  `{ items, totalCount, page, pageSize }`. Do *not* invent `total` or
  `count`.

### 3.2 Seed data
`ForensicGraph.Infrastructure/Seeding/DatabaseSeeder.cs` runs during
`Program.cs` startup only when `env.IsDevelopment()`. It:
1. Applies pending EF migrations.
2. Bails out early if `crime_events` is non-empty (idempotent).
3. Uses a fixed random seed (`20260803`) so every developer sees the same
   demo world.
4. Places about a third of the events a few metres from an earlier one and
   groups events into locations by the same 50 m rule as the API, so the
   demo has shared locations. It also adds a few person associations.

### 3.3 Sub-resource routes
Composite-key deletions pass the extra key as a query parameter, not a
segment — the URL should read naturally when eyeballing logs:

```
DELETE /api/events/{eventId}/persons/{personId}?role=Victim
DELETE /api/events/{eventId}/links/{toEventId}
PUT    /api/persons/{personId}/associations/{otherPersonId}
```

The association routes accept the two ids in either order;
`PersonAssociation.OrderPair` maps them to the stored pair.

### 3.4 Configuration
The Postgres connection string is intentionally required. If it is
missing the API fails to start rather than falling back to a "helpful"
default that would silently hide a misconfiguration.

Store it in **user secrets**, never in `appsettings.json`:

```bash
cd backend/src/ForensicGraph.Api
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=…"
```

Settings for running behind a reverse proxy (used by the Docker setup, §10):

| Key | Meaning |
|---|---|
| `Bootstrap:AdminEmail`, `Bootstrap:AdminPassword` | The first administrator, created at start while there are no users (outside Development there are no demo accounts). |
| `ReverseProxy:KnownNetworks` | Comma-separated CIDR networks whose `X-Forwarded-For` / `X-Forwarded-Proto` are trusted (one proxy hop). Not set: the headers are ignored. |
| `DataProtection:KeysPath` | Folder for the keys of the session and antiforgery cookies; without it a container restart signs everybody out. |

### 3.5 CORS
`AddForensicGraphCors` allows exactly one origin: `http://localhost:5173`.
This is deliberate — for MVP we don't need multiple origins and refusing
`127.0.0.1` catches the class of bugs where developers mix the two
hostnames and get confusing preflight failures. Credentials are allowed
(`AllowCredentials`) because the session travels in a cookie.

### 3.6 Security
- **Sign-in:** ASP.NET Core Identity; passwords stored as salted PBKDF2
  hashes, minimum 15 characters (checked when a password is set). Lockout for 15 minutes after 5 failed
  attempts, plus at most 5 login attempts per minute per IP. An unknown
  e-mail, a wrong password and a locked account return the same error.
  Identity skips the password check for unknown and locked accounts, so
  `AuthController.Login` verifies the password against a throw-away hash in
  those cases; the response time then does not reveal whether an account
  exists.
- **Passwords:** an Admin sets the initial password and can reset it; users
  then change their own via *Change password* in the user menu
  (`POST /api/auth/change-password`, requires the current password).
- **Session:** `HttpOnly`, `SameSite=Strict` cookie (`Secure` outside
  Development), so page scripts cannot read it. Deactivation or a role
  change reaches open sessions within a minute.
- **CSRF:** every POST/PUT/PATCH/DELETE must carry an antiforgery token in
  `X-XSRF-TOKEN`, obtained from `GET /api/auth/csrf`.
- **Authorization:** login is required by default on every endpoint
  except `/healthz`, `/api/auth/login` and `/api/auth/csrf`. Writes need
  Analyst or Admin; user management and the audit log need Admin. The UI
  hides what a role cannot do, but the API enforces it.
- **Sensitive fields:** passport numbers and phones are masked for Viewers
  and in the audit log.
- **Audit log:** every change to events, persons, assignments, links and
  accounts is recorded with user, time and old/new values, in the same
  transaction as the change. A database trigger rejects UPDATE, DELETE
  and TRUNCATE on the log. The synthetic data generator (§3.10) writes
  without the audit interceptor on purpose: a bulk load is not a user action.
- **Hand-written SQL in migrations:** the audit trigger
  (`AuditLogAndRowVersion`) and the `graph_edges` view (`GraphEdgesView`)
  are created with raw SQL and are not part of the EF model. When squashing
  migrations, copy both into the new initial migration by hand.
- **Concurrent edits:** events and persons carry a row version
  (PostgreSQL `xmin`). Saving over someone else's newer change returns
  409 Conflict instead of silently overwriting it.
- **Headers:** `nosniff`, `X-Frame-Options: DENY`, a deny-all CSP for API
  responses, `no-referrer`; HSTS and HTTPS redirection outside Development.

### 3.7 Locations (`EVENT_LOCATED_AT`)
Every event with coordinates belongs to a `Location` node
(`crime_events.location_id`); events without coordinates have none.
The event keeps its own exact coordinates, the location only groups events
that happened at the same place.

- **50 m rule** (`CrimeEventService.AttachToLocationAsync`): the event joins
  the nearest location within `Location.MatchRadiusMeters` (50 m), otherwise
  a new location is created at the event's coordinates. A location's
  coordinates never move, so no event is ever further than 50 m from it.
- **Distance without PostGIS:** `GeoMath.BoundingBox` turns the radius into
  a latitude/longitude rectangle for an indexed range query
  (`ix_locations_latitude_longitude`), then `GeoMath.HaversineMeters`
  measures the few candidates exactly. Near the poles or the ±180° meridian
  the longitude filter is dropped.
- **Moving and deleting:** an update re-applies the rule only when the
  coordinates change. A location is deleted, in the same `SaveChanges`,
  when its last event moves away or is deleted. The foreign key is
  `RESTRICT`, so the database refuses to delete a location that still has
  events.
- **Existing databases:** migration `EventTypeLocationsAssociations` derives
  the event type from the title by English and Czech keywords (falling back
  to `other`) and groups existing events into locations with the same rule,
  in creation order. Its SQL mirrors `GeoMath`; change both together.

### 3.8 Person associations (`PERSON_ASSOCIATED_WITH_PERSON`)
`person_associations` records an undirected relationship between two
persons: a type (`family`, `partner`, `friend`, `accomplice`,
`businessContact`, `phoneContact`, `other`), a confidence from 1 to 5 and
an optional note. Each pair is stored once with the smaller id first:
`PersonAssociation.Create` orders the ids and the check constraint
`person_a_id < person_b_id` makes a reversed duplicate or a
self-association impossible. `Guid.CompareTo` orders ids the same way as
PostgreSQL compares `uuid` values; an integration test checks this.
Deleting a person deletes their associations.

`PersonAssociationService` checks that both persons exist, rejects a
self-association and an existing pair (in either order) with 409, and on
update changes only the type, confidence and note via
`PersonAssociation.Update`, comparing the row version first. The audit
entry's `EntityId` is `"{personAId}/{personBId}"`; `AuditLogReader` finds it
when filtering by either person's id.

`event_links` is undirected too: `from_event_id` is only the event the link was
created from. `CrimeEventService` refuses a second link of the same pair in either
order (409); the database itself does not enforce it.

### 3.9 Graph
The graph is not stored separately; it is read from the existing tables.

**Nodes and edges.** Three node types, `event`, `person` and `location`, with
ids `"{type}:{guid}"` (`GraphNodeRef`). Four undirected edge types:

| Edge | Between | Stored in |
|------|---------|-----------|
| `involvedIn` | person – event | `event_persons` (one row per role) |
| `linkedTo` | event – event | `event_links` |
| `locatedAt` | event – location | `crime_events.location_id` |
| `associatedWith` | person – person | `person_associations` |

**The `graph_edges` view** (migration `GraphEdgesView`) lists every edge in
both directions as `(src_type, src_id, dst_type, dst_id, edge_type)`, so a
walk follows a single relation. Its branches are plain `UNION ALL` without
`WHERE` or `GROUP BY`: only then does PostgreSQL push the walk's
`src_id = …` into each table's index (depth 3 from an event on 50 000
events: 8 ms instead of 0.5–4.3 s, see `docs/benchmarks/README.md`). As a
result a person with two roles in one event gives two rows and events
without coordinates give `locatedAt` rows with a NULL `dst_id`. **Every
reader of `graph_edges`, including the future ML module, must use
`DISTINCT` and skip NULL ids.** The view changes together with those four
tables and is copied by hand when migrations are squashed (§3.6).

**Neighbourhood** (`GraphService.GetNeighborhoodAsync`,
`GraphRepository.WalkAsync`) is one recursive CTE:

```sql
WITH RECURSIVE walk(node_type, node_id, depth) AS (
    SELECT 'person'::text, @start, 0
  UNION
    SELECT e.dst_type, e.dst_id, w.depth + 1
    FROM walk w
    JOIN graph_edges e ON e.src_type = w.node_type AND e.src_id = w.node_id
    WHERE w.depth < @maxDepth AND e.dst_id IS NOT NULL
)
SELECT node_type, node_id, MIN(depth) AS depth
FROM walk
GROUP BY node_type, node_id
ORDER BY depth, node_type, node_id
LIMIT @limit + 1;
```

`UNION` drops repeated `(node, depth)` rows, so cycles do not multiply the
work, and the depth bound ends the recursion. The service then loads the
nodes' fields, the edges between the found nodes and every node's
neighbour count, turns the roles of a person in an event into one edge and
links A→B and B→A into one `linkedTo` edge. An edge id
`"{type}:{source}|{target}"` does not depend on how the edge was reached, so
the client merges responses without duplicates.

**Truncation and timeout.** The walk is ordered nearest first and asks for
one row more than `limit`; that extra row sets `truncated: true`, so a cut
graph keeps the nearest nodes. `hiddenNeighbours` on a node counts the
neighbours left out. Every graph query has a 5 s command timeout
(`GraphRepository.CommandTimeout`); a timeout becomes
`QueryTimeoutException`, which the API returns as 503 with a hint to reduce
the depth.

**Shortest path** (`GraphService.GetPathAsync`) is a bidirectional BFS in
C#: each step extends the smaller of the two frontiers by one level with
one `src_id = ANY(@frontier)` query (`ExpandAsync`) and skips nodes already
visited. A recursive CTE cannot share the visited set between branches:
the CTE variants took seconds on hubs, the BFS milliseconds (see
`docs/benchmarks/README.md`). No path within `maxDepth` is a normal result
with `found: false`, not a 404. With `ignorePlacesAndOfficers` the expand
query drops `location` neighbours and persons whose roles are all Officer
(`bool_and(role = 6)` over `event_persons`; a person without events is
kept), except the two ends: places and officers join unrelated cases and
make short but meaningless paths.

**Why not a graph database.** The graph is the relational data itself,
written through the same transactions, audit log and row versions as the
rest of the application. At the expected size (tens of thousands of events,
hundreds of thousands of edges) the indexed CTE answers a depth-3
neighbourhood in milliseconds (§3.11). A second store such as Neo4j would
need synchronisation, its own backups and its own access control without a
measurable gain.

### 3.10 Synthetic data generator
`backend/tools/ForensicGraph.DataGenerator` fills a separate database with a
synthetic criminal network for benchmarks and, later, link-prediction
experiments. It builds entities with the domain factories, so the data obeys
the same rules as data entered through the API; locations are assigned with
`Location.FindNearest` in the order the events were created. Next to the
database it writes `ground_truth.json`: crews, associations left unrecorded,
noise associations, series and officers.

```bash
dotnet run --project backend/tools/ForensicGraph.DataGenerator -- \
  --connection "Host=localhost;Port=5433;Database=forensic_bench;Username=forensic;Password=forensic" \
  --events 10000 --seed 42
```

- The same `--events`, `--seed` and `--no-officers` give the same rows and ids.
- A database that already has events, persons or locations is refused unless
  `--wipe` is given; `--wipe` empties the data tables, not users or the audit log.
- No audit rows are written (see §3.6).
- A new required field or a new relation in the domain model needs a change
  in the generator and its tests too.
- `--event-chains` adds event chains for event-link prediction and their decoys
  (`DatasetGenerator.Chains.cs`, vocabularies in `ChainCatalog.cs`): events that
  belong together but share no person. They use a random generator of their own
  and are placed after the base dataset, so the base rows stay exactly the same
  (`EventChainTests`). The event types `TrafficOffense`, `VehicleTheft` and
  `Harassment` occur only there.

Options, the data model and the ground-truth format are described in
`backend/tools/ForensicGraph.DataGenerator/README.md`.

### 3.11 Graph benchmark
`backend/tools/ForensicGraph.Benchmark` times the graph queries through
`GraphService` (no HTTP) on databases filled by the generator and writes
`docs/benchmarks/graph-<date>.md` and `.csv`. It also runs every neighbourhood
with `LevelWalkRepository` (BFS by levels) and checks that it returns the same
nodes as the recursive CTE. Run it in Release; the commands, the method and the
results are in `docs/benchmarks/README.md`.

### 3.12 Link prediction experiments
`ml/` is a separate Python 3.12 project (package `fgml`) that evaluates link
prediction between persons on the generator's databases and on the CAVIAR network.
It reads the tables directly (`event_persons` with roles, `person_associations`,
`crime_events`) and the generator's ground truth from `data/synthetic/`; it never
writes to the database. Set-up, data and the commands that reproduce every table
are in `ml/README.md`; the results and their discussion are in
`docs/ml/experiments-2026-12-26.md`.

Readers of `graph_edges` (§3.9) must use `DISTINCT` and skip NULL ids; the
experiments avoid the view and build their person graphs from the tables.

### 3.13 Suggested associations (link prediction in the application)
The application suggests associates of a person with the method the
experiments chose (§3.12): **Adamic–Adar on the co-offending graph**
(G-co-offend). Two persons are adjacent if they have a recorded association
or were both `Suspect` or `Perpetrator` in one event; other roles connect no
one. A candidate of person *s* is a person at distance 2 who is not a
neighbour of *s*: neither a recorded associate nor a fellow suspect or
perpetrator. Neighbours are visible in the person's events already, so
suggesting them would add nothing (these are the experiments' "hard"
pairs, §3.12). The score is `Σ 1 / ln deg(w)` over the common contacts *w*,
as in `ml/fgml/scores.py`.

- **Computed on request, never stored.** `LinkSuggestionService` reads the
  edges of the source persons, then the edges of their neighbours (two
  queries, `LinkSuggestionRepository`), and passes them to
  `LinkSuggestionScorer`, a pure function in Application. There is no batch
  job and no Python at run time; the suggestions always match the current
  data and cannot be mistaken for recorded facts.
- **Explanation.** Each suggestion carries the number of common contacts,
  the five strongest of them with their weight and how each of the two
  persons is linked to them, and the number of shared offence events.
- **Confirm** is an ordinary `POST /api/persons/{id}/associations`.
  **Dismiss** stores a `DismissedSuggestion` (`dismissed_suggestions`, one
  row per unordered pair like `person_associations`, with reason, user name
  and time); the pair is then left out for everyone. Dismissals are audited
  and removed with either person.
- **Endpoints:** `GET /api/persons/{id}/suggestions?limit=10` (all roles,
  limit 1–50); `POST|DELETE /api/persons/{id}/suggestions/{otherId}/dismissal`
  (Analyst, Admin; POST takes `{ reason }`, repeated POST changes nothing,
  409 if the pair is already associated); `POST /api/graph/suggestions` with
  `{ personIds, limit }` (all roles, at most 300 ids, limit 1–100, default 20)
  returns the best pairs among the given persons. It is a read sent as POST
  because 300 ids do not fit into a URL.
- **Checked against Python.** `ml/experiments/check_app_suggestions.py` asks
  a running API for the suggestions of a random sample of persons and
  compares them with `fgml`. On `fg_bench_10k` (200 persons, 718
  suggestions) all scores agreed within 1e-4 and no candidate was missing;
  the median response time was 10 ms (p95 22 ms).

### 3.14 Possibly related events (event-link prediction)
Events that belong to one case although they share no person (a getaway car
caught speeding, a courier's car ticketed abroad, one stalker behind several
complaints). Unlike §3.13 the model is trained, so it runs as a **batch job
in Python** and the application only reads its results.

- **Batch job.** `python -m fgml.events.suggest --database <db>` (connection
  from `FG_ML_DSN`, see `ml/README.md`). It trains the logistic regression of
  `ml/fgml/events/` on the recorded event links, scores the candidate pairs
  whose events are not in one case yet (joined by recorded links, directly
  or through other events), keeps per event the 10 best with probability
  ≥ 0.2, and in one transaction adds a row to `event_link_model_runs` and
  replaces the contents of `event_link_suggestions`. It never writes to
  `event_links`. With fewer than 20 recorded links it stops without changes.
  On `fg_ev_10k` (11 459 events, 221 434 candidate pairs, 509 recorded
  links) it stores 5 842 suggestions in about 8 s.
- **Tables** (migration `EventLinkSuggestions`, entities in
  `Domain/CrimeEvents`): `event_link_suggestions` (one row per unordered
  pair, `event_a_id < event_b_id`, probability 0–1, explanation as `jsonb`
  `{"factors": [{factor, effect, text}], "sharedWords": [...]}`, run id;
  cascades with either event and with the run), `event_link_model_runs`
  (time, model version, training pairs, candidates, suggestions,
  coefficients as `jsonb`), `dismissed_event_suggestions` (like
  `dismissed_suggestions`; audited, removed with either event).
- **Reading.** `EventSuggestionService` shows at most 5 suggestions per event
  from 0.3 up, leaving out pairs linked or dismissed since the run; the
  stored margin (10 from 0.2) keeps the list full after a few
  confirmations. An explanation of an unexpected shape is shown without
  factors rather than failing.
- **Endpoints:** `GET /api/events/{id}/suggestions` (all roles; the
  suggestions and the run they come from);
  `POST|DELETE /api/events/{id}/suggestions/{otherId}/dismissal` (Analyst,
  Admin; POST takes `{ reason }`, repeated POST changes nothing, 409 if the
  events are already linked); `GET /api/events/suggestion-runs/latest` (204
  if the job has not run); `POST /api/graph/event-suggestions` with
  `{ eventIds, limit }` (all roles, at most 300 ids, limit 1–100, default
  10) returns the best pairs among the given events. **Link** in the UI is
  the ordinary `POST /api/events/{id}/links`.
- **Probability.** The model is trained with 10 sampled negatives per
  positive, so its probabilities are too high. Of the pairs shown on three
  generated datasets (`ml/experiments/event_link_reliability.py`), 13.6 %
  were correct at 0.3–0.5, 52.6 % at 0.7–0.9 and 69.3 % at 0.9–0.99. The UI
  therefore calls the number a *model estimate* and explains this in a
  tooltip. Stronger regularisation did not help (`ml/README.md`).
- **Response times** on `fg_ev_10k`: `GET /api/events/{id}/suggestions`
  median 3.5 ms (p95 4.5 ms, 200 random events); the graph request with 300
  events 6 ms.
- **Stale results.** Events created after the run have no suggestions, and a
  link recorded after the run hides only that pair, not other pairs it puts
  into one case, until the job runs again.

### 3.15 Statistics and case analysis
The statistics module of the specification (§3.4) and the description of a
case. Both are read-only and open to every role; they live in
`Application/Analysis` (`AnalysisService`, the pure `NetworkStatistics`) and
`Infrastructure/Analysis/AnalysisRepository`.

- **`GET /api/statistics?from=&to=`** (UTC, `to` exclusive, both optional;
  `from ≥ to` is 400). The period limits the event count, the counts by type
  and severity, the monthly trend and the hotspots; the network figures are
  always of the whole database.
  - Counts are `GROUP BY` queries in PostgreSQL. Months are UTC calendar
    months; the service fills empty months between the first and the last
    with 0.
  - **Hotspots:** the 10 locations with most events, with their most common
    type.
  - **Network:** nodes are all events and all persons except those whose
    every role is Officer; edges are participations in any role but Officer
    (one per person and event), event links and associations (one per
    pair). Places are not edges, as in §3.13. The network is loaded as id
    pairs and processed in memory: **degree** of a person = events +
    associations (top 10, ties by events, then id); **components** by
    union–find, reported as count, largest, single nodes and five size
    classes (1, 2–5, 6–20, 21–100, more).
  - On `fg_ev_10k` (11 459 events, 15 685 persons) the request takes a
    median of 135 ms (p95 159 ms, 20 requests): 22 153 of 27 104 nodes are
    in one component, 287 are single.
- **`GET /api/events/{id}/case`** (404 for an unknown event): breadth-first
  search over `event_links` in both directions, one query per level, at most
  500 events (`truncated` then true). It returns the events oldest first with
  type, severity, time and place (the location's coordinates, else the
  event's own) and the number of links among them. Median 4.2 ms (p95
  7.6 ms) for 100 linked events of `fg_ev_10k`.
- **Hours and weekdays are counted in the browser** (`CaseAnalysis.vue`), in
  the viewer's time zone, the zone every time in the UI is shown in. The
  database keeps no time zone per place, so an event in Kyiv appears one
  hour later than its local time to a viewer in Prague.
- **Busy bins:** a bin is named when it holds at least 2 events and at
  least twice the even share (`2 × events / bins`). On the generated
  stalking case of seed 42 (18 episodes after linking the two victims'
  cases), the named hours are 07 and 18, the hours in which the generator
  starts that stalker's morning and evening windows.

Tests: `NetworkStatisticsTests` (components, degree order, month filling)
and `AnalysisApiTests` (counts in a period only this class uses, 400 and
401, the case through intermediate events).

---

### 3.16 Possible next event (forecast)
How a case may go on: the chance of another event and its likely type,
hours, weekdays and places. A batch job in Python learns from the history of
all cases; the application only reads the result, as in §3.14.

- **Batch job.** `python -m fgml.forecast.job --database <db> [--as-of
  <date>]`; `python -m fgml.run_all` runs §3.14 and this one. The model is
  described in `ml/README.md`, Forecast. `--as-of` is the moment the
  forecast looks ahead from (default: the latest event in the database);
  nothing later is used, so an earlier date replays the past. In one
  transaction the job adds a row to `forecast_runs` and replaces
  `case_forecasts`. It writes nowhere else. With fewer than 20 past next
  events it stores nothing.
- **Tables** (migration `CaseForecasts`): `forecast_runs` (time, `as_of`, time
  zone of the hours, model version, training sizes, coefficients) and
  `case_forecasts` (one row per case: `event_ids uuid[]` with a GIN index, last
  event, `probability7`, `probability30`, `details` as `jsonb`). An array has
  no foreign key, so events may be deleted or linked after the run.
- **Reading** (`Application/Forecasts/ForecastService`). The case is found
  through recorded links with a recursive CTE. A forecast is `isStale` when
  the case's events up to `as_of` are no longer those it was made from.
  `followedBy` is the first event of the case after `as_of`.
- **Endpoints** (all roles): `GET /api/events/{id}/forecast` (`run` null: the
  job has not run; `forecast` null: the event had no linked events then) and
  `POST /api/graph/forecasts` with `{ eventIds }` (at most 300), the forecasts
  of their cases from 0.1 within 30 days, at most 10.
- **Response times** on `fg_ev_10k`: `GET …/forecast` median 6.8 ms (p95
  10.3 ms, 100 linked events); the graph request with 300 events 17 ms.
- **In the graph** a forecast is a `FutureEvent` of `GraphCanvas`: a dashed,
  unfilled node placed in the free space next to the latest event of the case
  on screen. It is left out of the layout, of paths and of expansion.

Tests: `ml/tests/test_forecast.py` (among them: changing or removing what
happened after `as_of` does not change a forecast) and `ForecastApiTests`.

## 4. Frontend architecture

Vue 3 + `<script setup>` TypeScript, Pinia for state, Vue Router for
navigation, Leaflet for the map, Cytoscape for the graph, Axios for HTTP.

### 4.1 Layers
- **`types/api.ts`** is the single source of truth for the wire shapes.
  Components never invent their own event/person types.
- **`services/`** wraps `axios` per resource (`eventsApi`, `personsApi`,
  `locationsApi`, …). This layer knows about URLs and status codes.
  `apiError.ts` turns errors into messages (`formatApiError`) and detects
  409 (`isConflict`).
- **`stores/`** owns state and calls services. One store per domain area
  (`events`, `persons`, plus `ui` for cross-cutting UI flags).
- **`composables/`** for reactive helpers reusable across views
  (`useSeverity`, `useEventType`, `useEventRole`, `useAssociationType`,
  `useGraphStyle`, `useDateTime`).
- **`components/`** are dumb UIs bound to stores; they don't call axios
  directly.
- **`views/`** are route-level entry points that compose components.

### 4.2 State sync pattern
Every mutation on `stores/events.ts` that changes the currently-selected
event calls `refreshSelected()` afterwards, so `EventDetailPanel`'s
persons and links stay accurate without prop-drilling. `update()` also
replaces the event in the loaded list, so its marker moves or recolours
without reloading the map.

Data that only one component shows is loaded by that component, not by a
store: `EventDetailPanel` fetches the event's place with `locationsApi`
and `PersonAssociations.vue` (in the expanded row of `PersonsView`) loads
and edits one person's associations. `PersonsView` bumps a per-person key
to reload an expanded list after a change made elsewhere.

### 4.3 Editing and conflicts
`NewEventDialog` and `NewPersonDialog` create and edit. The `ui` store
opens them in edit mode with `openEditEventDialog(event)` /
`openEditPersonDialog(person)`, which set `editingEvent` / `editingPerson`;
closing the dialog clears them. Edit mode pre-fills the form and sends the
loaded `version` with the PUT. On a 409 (`isConflict`) the dialog keeps the
user's input and offers *Load latest version*, which reloads the record and
its new `version`. Inline association editing follows the same pattern.

The UI never uses `window.confirm`: destructive actions show an inline
confirmation with **Delete**/**Remove** and **Cancel**.

### 4.4 Map filters: type and period
`MapView` filters the already loaded events on the client; the API filters
(`types`, `from`, `to`) are available but not used by the map. The period is given
in local days, both included, and kept in the UI store until a reload or sign-out.
The selected types are stored in `localStorage` under `fg.map.eventTypes`
(inside `try/catch`, so private mode still works); an empty selection
means all types.

### 4.5 Formatting
- Dates displayed in the UI use the `useDateTime` composable which
  formats to European `dd.MM.yyyy HH:mm` in local time.
- Dates are entered with `DateInput.vue`, not `<input type="date">`: the native field
  follows the language of the browser (month first in an American one). Its model is an
  ISO day; the native input is only used for the calendar.
- Datetimes sent to the API are converted local → ISO-8601 UTC by the
  same composable. Never `.toISOString()` a naïve string.
- Severity 1–5 maps to a fixed green→red palette in `useSeverity`.

### 4.6 API base URL and authentication
In development the Vite dev server forwards `/api` to the backend on
port 8080 (`vite.config.ts`), so `VITE_API_BASE_URL` in `.env.development`
is empty and requests go to the same origin. Set it to a full URL only if
the API is served elsewhere.

`services/apiClient.ts` sends the session cookie and adds the CSRF token to
every state-changing request. A 401 response signs the user out and returns
to the login page. Role checks in the UI come from `stores/auth.ts`.

### 4.7 Graph page
`views/GraphView.vue` is loaded lazily by the router, so Cytoscape and its
fCoSE layout are downloaded only when the graph is opened.

- **The URL says what is shown:** `/graph?node=person:{id}&depth=2`. The
  map (*Show in graph*, *Show place in graph*), the persons page and
  *Center here* in the node card only build this URL. *Open* in the node
  card goes the other way: `/?event={id}` selects the event on the map,
  `/persons?person={id}` expands the person's row.
- **`stores/graph.ts`** keeps the nodes and edges by id, the centre and the
  depth, so leaving the page and coming back shows the same picture; the
  navbar link returns to it. `expand` merges a depth-1 neighbourhood,
  `collapse` removes neighbours connected to nothing else on screen,
  `findPath` merges the path and highlights it. The server's
  `hiddenNeighbours` goes stale once responses are merged, so the store
  keeps every node's degree and derives the hidden count from the edges on
  screen.
- **Limits:** a graph opens with up to 150 nodes, at most 300 are on screen
  (`MAX_NODES`); beyond that expanding and path search show *Too many nodes
  on screen*. Paths are looked for up to 4 edges.
- **Overlapping requests:** every `load()` bumps a generation counter; a
  response for a graph that has been replaced is dropped, while expansions
  of the same graph all merge. `isLoading` counts requests in flight.
  `loadError` replaces the graph with an error, `actionError` is a banner
  over a graph that stays as it was.
- **Sign-out:** `stores/auth.ts` resets the events, persons and graph stores
  on sign-out and when the session expires, so the next user does not see
  the previous one's data.
- `components/GraphCanvas.vue` only mirrors the store into Cytoscape,
  `GraphNodeCard.vue` is the side panel, and names and colours of node and
  edge types live in `useGraphStyle`.
- **Predicted links** (§3.13, §3.14) are not in the store: `GraphView` asks
  `POST /api/graph/suggestions` for the persons on screen and
  `POST /api/graph/event-suggestions` for the events on screen whenever
  either set changes, and passes both to the canvas as `predictedEdges`
  (a `PredictedEdge` carries `person` or `event`). They are drawn dashed (the
  only dashed lines) and excluded from the fCoSE layout, so switching them on
  moves nothing. `SuggestionExplanation.vue` renders the reasons of a person
  pair in the edge tooltip and in `PossibleAssociations.vue` on the Persons
  page; `EventSuggestionReasons.vue` those of an event pair in the tooltip
  and in `RelatedEventSuggestions.vue` in the event panel.

### 4.8 Statistics page and case on the map
- `StatisticsView.vue` (route `/statistics`) loads `GET /api/statistics`
  once and again on **Apply**. Dates from the date inputs are sent as UTC
  midnights, the `to` date as the midnight after it, so both ends are
  included. **Map** of a hotspot stores the place as the remembered map view
  (`uiStore.saveMapView`) and opens the map.
- `BarChart.vue` is a dependency-free single-series column chart (one hue,
  hover text per column, an accessible name listing every value), used for
  the monthly trend and in the case analysis. Type and severity bars are
  plain HTML in the page.
- **Case on the map:** `CaseAnalysis.vue` puts the case's points into
  `uiStore.caseOnMap`; `MapView` draws them as rings in their own layer,
  fits the map to them and shows a banner with **clear**. The rings stay
  until cleared, also when the user leaves the map and returns.

---

## 5. Recipes

### 5.1 Add a new domain entity end-to-end

1. **Domain**: add the class under `ForensicGraph.Domain/…`. Keep it
   framework-free.
2. **Application**: create `EntityDto`, `EntityWriteDto`, an
   `IEntityService` + implementation, an `IEntityRepository`, and a
   FluentValidation validator.
3. **Infrastructure**:
   - Add a `DbSet<Entity>` to `ForensicGraphDbContext`.
   - Add an `IEntityTypeConfiguration<Entity>` under
     `Infrastructure/Persistence/Configurations`.
   - Implement `EntityRepository : IEntityRepository`.
   - Create a migration:
     ```bash
     cd backend/src/ForensicGraph.Infrastructure
     dotnet ef migrations add AddEntity --startup-project ../ForensicGraph.Api
     ```
4. **Api**:
   - Add `EntitiesController` under `Controllers/`.
   - Register the service + repository in `Program.cs` via the DI setup.
5. **Frontend**:
   - Extend `types/api.ts` with `EntityDto` and `EntityWriteDto`.
   - Create `services/entityApi.ts`.
   - Create `stores/entity.ts`.
   - Build the view / dialog components.
   - Add the route in `router/index.ts` if the entity gets its own page.

### 5.2 Add a new event field

1. Add the property to `CrimeEvent` (Domain) and the migration.
2. Extend `CrimeEventDto` / `CrimeEventWriteDto`.
3. Update the FluentValidation validator.
4. Update the mapping in `CrimeEventService`.
5. Mirror the property in `frontend/src/types/api.ts`.
6. Surface it in `NewEventDialog.vue` and `EventDetailPanel.vue`.

### 5.3 Change severity palette

Everything is in `frontend/src/composables/useSeverity.ts` — that
composable feeds both the map markers and the New Event dialog swatch.
No CSS changes needed elsewhere.

### 5.4 Reseed the database

The seeder short-circuits when data exists, so reseed by dropping the
tables:

```bash
docker compose exec postgres psql -U forensic -d forensic_graph -c "TRUNCATE crime_events, persons CASCADE;"
```

Then restart the API.

---

## 6. Testing

### 6.1 Backend

```bash
dotnet test backend/src/ForensicGraph.sln
```

xUnit is the test framework. Application services use in-memory
substitutes for repositories. Integration tests (API security, graph,
data generator) need PostgreSQL and are skipped unless `FG_TEST_POSTGRES`
points at a server where the user may create databases; each test creates
its own `fg_test_…` database and drops it afterwards:

```bash
FG_TEST_POSTGRES="Host=localhost;Port=5433;Username=forensic;Password=forensic" \
  dotnet test backend/src/ForensicGraph.sln
```

### 6.2 Frontend

There are no unit tests for the MVP. The frontend is validated by the
typechecked production build:

```bash
cd frontend && npm run build
```

`vue-tsc` runs during the build, so any type error fails CI.

---

## 7. API reference (Doxygen)

The backend ships with a Doxygen configuration that renders the XML
`/// <summary>` comments (methods, classes, DTOs, controllers) into a
browsable HTML site. Use it as a quick reference for individual types
that this guide does not cover in prose.

### 7.1 Prerequisites

Install Doxygen once per machine:

```bash
# macOS
brew install doxygen

# Debian / Ubuntu
sudo apt-get install doxygen

# Windows
winget install DimitriVanHeesch.Doxygen
```

Optional (enables class-diagram and dependency-graph output):

```bash
brew install graphviz            # macOS
sudo apt-get install graphviz    # Debian / Ubuntu
```

After installing Graphviz, flip `HAVE_DOT = YES` in `Doxyfile` at the
repo root, then regenerate.

### 7.2 Generate the docs

From the repository root:

```bash
doxygen Doxyfile
```

Output is written to `docs/api/html/`. Any warnings land in
`docs/api/doxygen-warnings.log`.

The `docs/api/` folder is generated output and is not committed —
regenerate whenever the XML doc comments change.

### 7.3 Open the docs

```bash
# macOS
open docs/api/html/index.html

# Linux
xdg-open docs/api/html/index.html

# Windows (PowerShell)
Start-Process docs/api/html/index.html
```

The landing page is this Developer Guide plus the top-level README.
Use the left-hand tree or the search box (top-right) to jump into
individual namespaces:

- `ForensicGraph.Domain` — aggregate roots and value objects
- `ForensicGraph.Application` — services, DTOs, repository contracts
- `ForensicGraph.Infrastructure` — EF Core context, configurations, repositories
- `ForensicGraph.Api` — controllers, request models, middleware

### 7.4 Serve the docs locally (optional)

If you prefer a URL over `file://`, any static server works:

```bash
cd docs/api/html
python3 -m http.server 8000
# open http://localhost:8000
```

---

## 8. Git conventions

- Trunk is `develop`. `main` is protected and receives releases only.
- Every feature ships as `feature/<slug>` merged with a PR into
  `develop`.
- Commits are backdated to the summer/autumn of 2026 to reconstruct the
  development timeline for the thesis defence. The pattern is:

  ```bash
  GIT_AUTHOR_DATE="2026-08-19T20:11:37+0200" \
  GIT_COMMITTER_DATE="2026-08-19T20:11:37+0200" \
  git commit -m "…"
  ```

- OpenSpec change proposals live under `openspec/changes/`. The current
  change tracks all seven implementation chunks:
  `openspec/changes/investigation-map-mvp/`.

---

## 9. Known limitations

- **No access by case.** Every signed-in user sees all events and persons;
  roles only decide who may change data and who manages users and the
  audit log.
- **No encryption at rest.** The database and its backups are plain
  PostgreSQL files; passport numbers and phones are masked for Viewers but
  stored in clear text. Use an encrypted disk or volume.
- **No two-factor authentication.** Sign-in is e-mail and password only
  (§3.6).
- **Reads are not audited.** The audit log records changes, not who viewed
  an event, a person or the graph.
- **Identity columns are PascalCase.** The Identity tables are renamed to
  snake_case (`users`, `roles`, …), but their columns keep Identity's names
  (`"PasswordHash"`, `"NormalizedEmail"`), so SQL has to quote them.
- **The 50 m place rule is a heuristic.** The radius
  (`Location.MatchRadiusMeters`) is a judgement call: two buildings across
  a street may become one place, a large site may split into several
  (§3.7).
- **Persons page shows the first 200 persons.** Its search box filters
  only those; the autocompletes in the event panel, the associations and
  the graph search the whole database on the server.
- **Map size.** The map loads all events once (at most 50 000 markers, with a warning
  above that) and filters them by type and period in the browser; the `from` and `to`
  of `map-points` are not used by it.
- **Graph size.** A graph opens with at most 150 nodes and holds at most
  300 on screen; the path search looks up to 4 steps.
- **Suggestions see only offender roles and recorded associations.** A
  connection through a shared place, phone or vehicle is not used, and a
  person who appears in no event as suspect or perpetrator and has no
  association gets no suggestions. Namesakes are not told apart: the
  analyst checks the person before confirming (§3.13).
- **Statistics load the whole network per request.** About 135 ms at 10 000
  events; at much larger sizes the network figures would need caching or a
  batch computation like §3.14.
- **Forecasts know only recorded links.** Where part of a case is not
  linked, the chance of another event is underestimated, and a case of one
  event has no forecast. They were checked on generated data only
  (`ml/README.md`, Forecast).
- **Event suggestions are batch results.** They are as fresh as the last run
  of `fgml.events.suggest`, which is started by hand; the shown estimate is
  not a calibrated probability, and the descriptions are compared in English
  only (§3.14).
- **No frontend tests.** Only the type-checked build gates the frontend.
- **CORS is single-origin.** Only `http://localhost:5173` is allowed
  (§3.5).
- **Location race.** Two events created at the same moment, a few metres
  apart and with no location nearby, can each create their own location.
  Attaching an event to a location while the location's last other event
  is being deleted is a rare race: the database rejects the save, the user
  gets 409 Conflict and repeating the request succeeds.

## 10. Deployment with Docker

`docker-compose.demo.yml` at the root starts the whole application (README, "Run
everything with Docker"). It is a Compose project of its own, `forensic-graph-demo`, with
its own database: the administrator from `.env` and the demo data are created only in an
empty database, so sharing the development database would leave out both. `docker compose
-f docker-compose.demo.yml down -v` therefore deletes demo volumes only. The images: `backend/Dockerfile` (targets `api` and `generator`),
`frontend/Dockerfile` (nginx with the built app), `ml/Dockerfile` (the batch jobs, `fgml.run_all`).

**Start order.** `postgres` (healthy) → `migrate` (exits 0) → `api` (healthy:
`GET /healthz` from inside the container) → `seed` (exits 0) → `ml`; `web` starts when
the API is healthy. A failed one-shot step stops the ones after it.

- **Migrations are explicit.** Outside Development the API refuses to start with pending
  migrations (`PersistenceConfigurationExtensions`), so a schema change is never applied
  by accident. `migrate` runs the EF Core migration bundle (`efbundle`, built in the API
  image with `dotnet ef migrations bundle`) before the API starts.
- **Demo data** comes from the generator with `--if-empty`: only an empty database is
  filled, so data entered in the application survives restarts. The dataset is the one
  of the experiments (10 000 events, seed 42, `--event-chains`; `FG_DEMO_EVENTS` changes
  the size). `ml` then stores the same 5 842 suggestions as on `fg_ev_10k`.
- **TLS** ends at nginx (`frontend/nginx/default.conf`): HTTPS on port 8443, TLS 1.2
  and 1.3, plain HTTP on that port redirected. On the first start
  `10-self-signed-cert.sh` creates a self-signed certificate for `localhost` in the
  volume `web-certs`; a trusted certificate can be put there instead
  (`cert.pem`, `key.pem`).
- **The API is not published.** Only nginx is reachable from the host (the demo database
  is not published either). The API runs in Production mode: Secure cookies,
  HSTS and HTTPS redirection (localhost is excluded from HSTS by ASP.NET Core), no
  Swagger, no stack traces, no demo accounts.
- **Forwarded headers.** nginx sets `X-Forwarded-For` to the client address (it does not
  append) and `X-Forwarded-Proto`; the API trusts them only from the compose network
  (`ReverseProxy:KnownNetworks`, the subnet fixed in compose, `FG_DEMO_SUBNET`). The
  login rate limit therefore counts per real client, and a client cannot reset it by
  sending its own `X-Forwarded-For`.
- **Security headers of the app** (`frontend/nginx/security-headers.inc`): a CSP that
  allows scripts only from the site itself, styles also inline (Vue and Leaflet set
  element styles), images also from the OpenStreetMap tile servers, requests only to the
  site itself; plus `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`.
  No HSTS for `localhost`, which would force HTTPS on every local port, including the
  Vite dev server. The API keeps its own stricter headers on `/api`.
- **Non-root.** The API, generator and ML containers run as unprivileged users.
- **Keys** of the session and antiforgery cookies are kept in the volume
  `api-keys` (`DataProtection:KeysPath`), so a restart does not sign users
  out. They are stored unencrypted in that volume (the API logs a warning about it); a
  real deployment would protect them with a certificate or a key vault.

**Checked** without Docker images (the cloud environment cannot pull them): the same
commands as the containers, on one machine: migration bundle on an empty database (10
migrations, audit triggers, `graph_edges` view), API in Production behind nginx with the
generated certificate, generator `--if-empty` twice (second run writes nothing), ML job
(5 842 suggestions). In Chrome: sign-in, map, event suggestions, statistics, graph and a
reloaded deep link work with no CSP violation; the cookies are `Secure`, `HttpOnly`,
`SameSite=Strict`; a sixth login attempt within a minute gets 429 although every attempt
sent a different `X-Forwarded-For`; a session survives an API restart.

