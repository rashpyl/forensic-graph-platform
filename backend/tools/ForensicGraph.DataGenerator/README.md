# ForensicGraph.DataGenerator

Console tool that fills a database with a synthetic but realistic criminal
network: for performance measurements, for checking the map and the graph with
many points, and as labelled data for link prediction later. The same
`--events` and `--seed` always produce the same data, including ids.

## Run

```bash
dotnet run --project backend/tools/ForensicGraph.DataGenerator -- \
  --connection "Host=localhost;Port=5433;Database=forensic_bench;Username=forensic;Password=forensic" \
  --events 10000 --seed 42 [--wipe] [--truth path.json] [--no-officers] [--recorded-share 0.7]
```

| Option | Meaning |
|---|---|
| `--connection` | PostgreSQL connection string. The database is created and migrated if needed. |
| `--events` | Number of crime events, 10 to 1 000 000. |
| `--seed` | Random seed, default `42`. |
| `--wipe` | Empty `crime_events`, `persons`, `locations`, `event_persons`, `event_links`, `person_associations` and `dismissed_suggestions` first. Users and the audit log stay. |
| `--truth` | Where to write the ground truth. Default `data/synthetic/ground_truth-<events>-seed<seed>.json` (with `-no-officers` when officers are left out), relative to the current directory; the folder is created if needed. |
| `--no-officers` | Leave police officers out. Everything else (events, other people, associations, ids) stays the same as with officers. |
| `--recorded-share` | Share of crew associations that are recorded, 0 to 1, default `0.7`. Only for sensitivity experiments; everything except which crew associations are recorded stays the same, and the truth file gets the suffix `-recorded<share>`. |

Exit codes: `0` done, `1` the database already has events, persons or
locations and `--wipe` was not given, `2` invalid options.

Use a separate database (for example `forensic_bench`), not the development
one. If the API runs against the generated database, the demo seeder skips it
because events already exist; the demo accounts are still created.

## No audit entries

The generator builds its own `DbContext` **without**
`AuditSaveChangesInterceptor`. A bulk load is not a user action, and auditing
it would add one audit row per inserted row. Everything is written in one
transaction, in chunks of 1000 rows with change detection off.

## What the data looks like

- **Period:** two years ending 2026-12-01 00:00 UTC, more events on Friday and
  Saturday and in the evening. Day and hour are drawn in the city's local time
  (Europe/Prague, Europe/Kyiv, Europe/Berlin, Europe/Vienna, Europe/Warsaw,
  with summer time) and stored in UTC; the time in the description is local.
  An event is entered 10 minutes to 48 hours after it happened (`created_at`).
  No event, person, location, association or link is created after the end of
  the period.
- **Cities:** Prague, Brno, Kyiv, Lviv, Berlin, Vienna, Warsaw, Kraków, each
  with streets, local names and phone prefixes, and hot spots where 40 % of
  events happen (within 20 m).
- **Locations:** assigned with the application's 50 m rule
  (`Location.FindNearest`) in the order the events were created, so the result
  is the same as entering the events through the API one by one.
- **Crews:** one per 40 events, 3–8 members, committing 60 % of all events;
  how active a crew is follows a capped power law. 70 % of a crew's events are
  of its preferred type.
- **Series:** half of the crews have one series of 3–8 events of their
  preferred type, within 300 m of each other, every 7–21 days. Half of the
  consecutive pairs are linked (`event_links`).
- **People:** about 1.5 per event. Repeat offenders with power-law activity,
  one-time offenders, civilians as victims, witnesses and reporters, officers
  in 15 % of events (their ids are listed in the ground truth, so they can be
  left out of an evaluation). Most people appear once or twice, a few in dozens
  of events. Only people who appear in an event are created.

### Recorded and hidden associations

Every pair inside a crew is really associated. 70 % of the pairs are recorded
in `person_associations` (55 % `accomplice`, the rest `friend`,
`phoneContact`, `family`, `businessContact`); 30 % are left out as
`unrecorded`.

`--recorded-share` changes the 70 %. One random draw per pair decides for every
share, and the values of an association recorded by default (date, confidence)
come from the same place whatever the share, so a lower share records a
subset of the associations recorded at a higher one and leaves the rest of the
dataset unchanged: events, persons, participants, noise and links are the same.
At the default share the output is byte for byte what it was before the option
existed.

60 % of recorded associations of the types `family`, `friend`,
`phoneContact`, `accomplice` and `businessContact` get a short note from a
template ("Siblings", "Frequent calls in phone records", …). The note depends
only on the pair, so it does not change anything else in the dataset.

About 30 % of crews with four or more members have a **late joiner**: a
member who joins 30–120 days before the end and appears only in 2–4 events
after that. None of their crew associations are recorded (`lateJoiner`). These
are the "future" links: with a time cutoff before the earliest join date they
lie entirely in the test period, the same way as a time-based split of CAVIAR.

### Noise

So that "has an association" does not simply mean "same crew":

- one background association per 10 events (`family`, `friend`,
  `phoneContact`, `businessContact`, `partner`) between people outside crews,
  20 % of them involving a crew member; listed in `noiseAssociations`;
- 15 % of independent events have a second offender with no association to
  the first, and 10 % of crew events include an outsider;
- one false lead per 100 events: a link between unrelated events in the same
  city.

## `ground_truth.json`

```jsonc
{
  "seed": 42,
  "events": 10000,
  "periodStart": "2024-12-01T00:00:00Z",
  "periodEnd": "2026-12-01T00:00:00Z",
  "crews": [
    { "id": 1, "city": "Brno", "preferredType": "burglary",
      "members": [ { "personId": "…", "joinedAt": null }, { "personId": "…", "joinedAt": "2026-09-14T00:00:00Z" } ],
      "events": [ "…" ] }                     // crew events by time
  ],
  "hiddenAssociations": [
    { "personAId": "…", "personBId": "…", "crewId": 1, "type": "accomplice",
      "reason": "unrecorded", "firstSeenTogether": "2025-03-02T21:40:00Z" }   // or "lateJoiner"; null if never in one event
  ],
  "noiseAssociations": [ { "personAId": "…", "personBId": "…", "type": "friend" } ],  // recorded, not crew
  "series": [ { "id": 1, "crewId": 1, "eventType": "burglary", "events": [ "…" ] } ],
  "officers": [ "…" ],                        // empty with --no-officers
  "recordedShare": 0.3                        // only when --recorded-share is not 0.7
}
```

Person ids are ordered as in `person_associations` (`personAId < personBId`).
