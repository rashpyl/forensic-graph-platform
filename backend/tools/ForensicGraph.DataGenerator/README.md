# ForensicGraph.DataGenerator

Console tool that fills a database with a synthetic but realistic criminal
network: for performance measurements, for checking the map and the graph with
many points, and as labelled data for link prediction later. The same
`--events` and `--seed` always produce the same data, including ids.

## Run

```bash
dotnet run --project backend/tools/ForensicGraph.DataGenerator -- \
  --connection "Host=localhost;Port=5433;Database=forensic_bench;Username=forensic;Password=forensic" \
  --events 10000 --seed 42 [--wipe] [--truth path.json] [--no-officers] [--recorded-share 0.7] \
  [--event-chains [--event-link-recorded-share 0.5]]
```

| Option | Meaning |
|---|---|
| `--connection` | PostgreSQL connection string. The database is created and migrated if needed. |
| `--events` | Number of crime events, 10 to 1 000 000. |
| `--seed` | Random seed, default `42`. |
| `--wipe` | Empty `crime_events`, `persons`, `locations`, `event_persons`, `event_links`, `person_associations`, `dismissed_suggestions`, `event_link_suggestions`, `event_link_model_runs` and `dismissed_event_suggestions` first. Users and the audit log stay. |
| `--if-empty` | Write only into a database without events, persons and locations; otherwise write nothing and exit with `0`. For start-up scripts such as the Docker demo, which run on every start. Not together with `--wipe`. |
| `--truth` | Where to write the ground truth. Default `data/synthetic/ground_truth-<events>-seed<seed>.json` (with `-no-officers` when officers are left out), relative to the current directory; the folder is created if needed. |
| `--no-officers` | Leave police officers out. Everything else (events, other people, associations, ids) stays the same as with officers. |
| `--recorded-share` | Share of crew associations that are recorded, 0 to 1, default `0.7`. Only for sensitivity experiments; everything except which crew associations are recorded stays the same, and the truth file gets the suffix `-recorded<share>`. |
| `--event-chains` | Add event chains for event-link prediction and their decoys (see [Event chains](#event-chains)), on top of `--events`. The truth file gets the suffix `-chains`. |
| `--event-link-recorded-share` | Share of chain links that are recorded, 0 to 1, default `0.5`; needs `--event-chains`. The truth file gets the suffix `-chains-linked<share>`. |

Exit codes: `0` done (or nothing to do with `--if-empty`), `1` the database
already has events, persons or locations and neither `--wipe` nor
`--if-empty` was given, `2` invalid options.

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

## Event chains

With `--event-chains` the generator adds events that belong together although they
**share no person**, so no path in the graph connects them: what links them is time,
place, type and the text of the description. The numbers are per 10 000 events
(at least one of each); all texts are in English.

| Scenario | Events | What links them |
|---|---|---|
| `getawayCar` (30) | A car is stolen (`vehicleTheft`, hours to ~6 months earlier, mostly within two weeks; 70 % in the same city), a shop is broken into at night (`burglary`), and a traffic camera records the same car speeding 1–15 minutes later, 0.3–3 km away (`trafficOffense`). | Place and time of burglary and speeding; the car (colour, model, body, sometimes a detail or part of the plate) in theft and speeding. |
| `courier` (25) | 1–3 phone scams of pensioners in one city (`fraud`) with a courier in the same car, then a parking ticket for that car in another city, 90 % in another country, 1–30 days later. | The car in the text; the order of the dates. |
| `stalking` (12) | One stalker, 2–3 victims in one city who do not know each other. Per victim a complaint and 4–8 days of episodes (`harassment`): the messages were sent from an iPhone via the public Wi-Fi of one of the stalker's 3–5 cafés or libraries, in his morning and evening hours. | Type, wording, city, the venues and the hours. Links between episodes of one victim (one case) are always recorded; links between victims never. |
| `stolenGoods` (30) | An apartment burglary with a distinctive item (serial number or engraving), offered for sale online or at a pawn shop 2–20 days later (`other`). | The item in the text; the order. |
| `skimming` (15) | 3–8 card frauds against different victims who all used the same ATM a few days earlier, sometimes a report of the device found on it (`fraud`). | The ATM, named only in the text. |

Every chain link (for example burglary–speeding and theft–speeding) is recorded as
an event link with the probability `--event-link-recorded-share` (default 0.5); the
others are what event-link prediction should find. One draw per link: a lower share
records a subset of the links recorded at a higher one, and nothing else changes.

**Decoys** look like chains but are not: about 470 traffic offences, car thefts and
thefts from cars with the same common cars; 30 night shop burglaries with a speeding
car close by within 30 minutes; iPhones stolen in the same cafés and harassment
complaints mentioning public Wi-Fi; burglaries and sale listings with the same items
but no mark; frauds naming a bank's ATM; phone scams with a courier car that is never
seen again. Chains and decoys use the same wording, so the template of a text does not
tell which is which.

Chains come from a random generator of their own and are placed after the base
dataset: the events, persons, places, associations and links of the same command
without `--event-chains` stay exactly the same (checked by the tests). A chain event
joins an existing place only if that place existed when the event was entered.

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
  "recordedShare": 0.3,                       // only when --recorded-share is not 0.7
  "eventChains": [                            // only with --event-chains
    { "id": 1, "scenario": "getawayCar", "note": "grey Kia Sportage SUV; stolen 52 days before the burglary.",
      "events": [ "…" ],                      // by time
      "links": [ { "fromEventId": "…", "toEventId": "…", "recorded": false } ] }
  ],
  "decoys": [ { "kind": "nearbyBurglaryAndSpeeding", "events": [ "…", "…" ] } ],
  "eventLinkRecordedShare": 0.5
}
```

Person ids are ordered as in `person_associations` (`personAId < personBId`).
