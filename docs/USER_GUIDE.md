# User Guide

**Audience:** Police officer / analyst using the Forensic Graph Platform.

**This document covers** every action available in the web UI, in the
order you would naturally discover them.

If you are looking for how to *install* the app, see [`../README.md`](../README.md).
If you are looking for how the app is *built*, see [`DEVELOPER_GUIDE.md`](./DEVELOPER_GUIDE.md).

---

## 1. Overview

The Forensic Graph Platform is an interactive world map for pinning crime
events, describing them, attaching the people involved, and manually
recording which events you believe are connected. The **Graph** page shows
how events, persons and places are connected.

Four pages are available from the navbar:

| Page           | Purpose                                                   |
|----------------|-----------------------------------------------------------|
| **Map**        | Primary workspace. All events are pins on a world map.    |
| **Persons**    | Searchable catalogue of every person known to the system. |
| **Graph**      | Events, persons and places as a network of connections.   |
| **Statistics** | Counts, trends, hotspots and the most connected persons.  |

Three navbar actions are always available:

| Button        | Effect                                                     |
|---------------|------------------------------------------------------------|
| ➕ New Event  | Enters *location-picking mode* on the map.                 |
| 👤 New Person | Opens the person-creation dialog from anywhere.            |
| ℹ  About      | Shows a short summary of the project.                      |

> **Note.** *New Event* is only enabled on the Map page — placing an event
> requires clicking the map to fix its coordinates.

![Main map view.](./images/user-guide/1.png)

---

## 2. Reading the map

- **Zoom** with the mouse wheel, `+` / `-` buttons, or pinch on a trackpad.
- **Pan** by dragging.
- **Marker clusters.** When many events overlap at your current zoom level
  they collapse into a numbered circle. Click a cluster to zoom into
  it, or keep zooming in — clusters break apart automatically.
- **Marker colour** encodes severity (1 = green, 2 = light green,
  3 = yellow, 4 = orange, 5 = red). A legend is anchored to the bottom
  right corner of the map.
- **Hover a marker** to see a compact tooltip with the event's title,
  address, type and severity.
- **Click a marker** to open the full detail panel on the right. The map
  zooms in to street level around the event.
- **Opening an event from another page** (e.g. *Open* on an event in the graph)
  zooms in until the event's pin leaves its cluster — events at exactly the
  same spot spread out around it — and then opens the panel.
- **The map remembers where you were.** When you come back from another
  page, it shows the same place and zoom, until you close the browser tab or
  sign out. An event opened from another page takes priority over the
  remembered view.

### Filtering the map by period

**From** and **To** in the top right corner show only events of these days (both
included, in your local time). Either can be left empty. **All time** removes the
limit. The numbers next to the event types follow the period. The period stays when
you visit another page and is cleared when you reload the app or sign out.

### Filtering the map by type

The **Event type** box in the top right corner lists all ten event types,
each with the number of events of that type on the map.

- Click a type to show only events of that type. Click more types to add
  them; click a selected type again to remove it.
- **All** removes the filter. Selecting every type is the same as *All*.
- *Showing X of Y events* under the chips tells you how many pins the
  filter leaves on the map.
- The filter only hides pins; it changes no data. Your browser remembers
  the choice, so it is still applied after you reload the page.

---

## 3. Creating a new event

1. Click **➕ New Event** in the navbar.
2. A banner appears at the top of the map:
   *"🎯 Click on the map to place the new event — cancel"*.
   Your cursor becomes a crosshair.
3. Click the exact spot on the map where the event happened.
4. The dialog opens with the coordinates pre-filled. Complete the form:

   | Field         | Notes                                                      |
   |---------------|------------------------------------------------------------|
   | Title         | Required. Max 200 characters.                              |
   | Type          | Required. Theft, burglary, robbery, assault, drug offense, fraud, vandalism, public disorder, homicide, traffic offense, vehicle theft, harassment or other. |
   | Description   | Required free text. Max 2000 characters.                   |
   | Address       | Optional human-readable address. Max 500 characters.       |
   | Occurred at   | Date and time in **local** (European) time. Required.      |
   | Severity      | 1–5. The colour swatch updates live.                       |

   ![New-event dialog.](./images/user-guide/2.png)

5. Click **Create event**. On success the dialog closes, the new pin is
   added to the map, and its detail panel opens automatically.

Events less than 50 m apart are treated as the same place: the new event
joins the closest existing place within 50 m, or becomes the first event of
a new place. The event keeps its exact pin either way. See
[4.2 Places](#42-places).

**To cancel** location-picking press `Esc` or click *cancel* in the banner.

---

## 4. Working with an event's detail panel

Clicking any marker opens the event's detail panel with these sections:
summary, place, persons, linked events, case analysis (when the event has
links), possible next event (likewise), possibly related events and danger
zone.

![Event detail panel.](./images/user-guide/3.png)

Viewers see the same panel without the editing controls (**✎ Edit**, the
add and ✕ buttons and the danger zone).

### 4.1 Summary
Title, severity chip, type, occurred-at (formatted `dd.mm.yyyy HH:mm`
in your local time zone), address, coordinates, place and description.
**Show in graph** under the title opens the event on the
[Graph page](#6-graph-page).

### 4.2 Places
A *place* groups events that happened at the same spot: every event with
coordinates belongs to the place within 50 m of it. Each event still keeps
its own exact pin. A new event joins the nearest place within 50 m; if
there is none, a new place starts at the event's pin. A place stays where
its first event was, so all its events are within 50 m of that point.

The **Place** row of the summary shows the place's address and:

- *N events at this place* — click it to list the other events there with
  their type, date and severity colour. Click one to open it in the panel.
- *Only this event* — no other event has happened at this place.
- *—* — the event has no coordinates, so it belongs to no place.

**Show place in graph** opens the place with all its events on the Graph
page.

When an event moves (see [4.3](#43-editing-an-event)) it joins a place
near its new position, and a place left without events disappears. Both
are recorded in the audit log.

### 4.3 Editing an event
Click **✎ Edit** in the panel header. The event dialog opens with every
field filled in, including the type and the coordinates. Change what you
need and click **Save**; the panel and the pin update immediately.

- **Coordinates** are latitude and longitude in decimal degrees. Change
  them to move the pin; leave both empty to remove the coordinates.
- **Type** — events from before types existed got one guessed from their
  title, and *Other* when no keyword matched. Correct them here.
- **Description** is required. Older events may have none; add one
  before saving.
- **Someone else saved first.** If another user changed the event after
  you opened the dialog, saving shows *Someone changed this event in the
  meantime* and nothing is overwritten. Click **Load latest version** to
  see their changes, apply yours again and save.

### 4.4 Persons
The list of persons already attached to this event, each with their role.

![Attaching a person to an event.](./images/user-guide/4.png)

**Add a person**
1. Type at least two letters of a name into the *Add person* box.
   Suggestions appear after. Under each name you see what tells namesakes
   apart: citizenship and passport number, e.g. *CZ · passport CZ8882910*
   (partly hidden for a Viewer). For a person without a passport number:
   the number of events and the latest one. Every person search looks like this — under
   *Add association*, on the graph start page and in *Find path to…*.
2. Click a suggestion.
3. Pick a role from the dropdown: *victim / suspect / witness /
   perpetrator / reporter / officer*.
4. Click **Add**.

**Remove a person from this event**
Click the ✕ next to their row. This only detaches them from *this* event;
the person record itself is preserved.

**Person doesn't exist yet?**
Open **👤 New Person** in the navbar, create them, then return to the
event and add them via the autocomplete.

### 4.5 Linked events
Events another officer (or you) has manually marked as related.

![Linked events section.](./images/user-guide/5.png)

**Link another event**
1. Start typing the other event's title in the *Link event* box.
2. Optionally enter a short note (max 500 chars) describing the reason.
3. Click **Link**.

**Unlink**
Click the ✕ next to an existing link.

Links are directional in the database (they have a "from" and a "to"),
but the detail panel shows the connection on both events — open either
event and the peer appears in its **Linked events** list.

### 4.6 Case analysis
Shown when the event has at least one link. The **case** is every event
joined to this one by recorded links, directly or through other events
(A–B and B–C put A, B and C in one case). The section describes it:

- the number of events and links and the period from the first to the
  last event;
- the event types;
- **Hour of day** and **Weekday**: how many events started in each hour
  and on each day. Columns with at least twice as many events as an even
  spread (and at least 2) are lighter and named above the chart, e.g.
  "most at 07:00–07:59, 18:00–18:59". Hover over a column for its count;
- **Places**: the places of the case, most events first;
- **Show the case on the map** marks the case's events with rings and
  zooms to them. A note at the bottom left of the map says how many are
  marked; **clear** removes the rings.

Times are in your browser's time zone, like every time in the application.
The analysis only describes what has been recorded; it does not predict
the next event (§4.7 does). It is most useful after linking: when you link a suggestion
from §4.8 that joins two cases, the case analysis shows both together.

### 4.7 Possible next event
Shown when the event has at least one link. A forecast for the case (§4.6),
learned from how all cases with linked events went on. It is a hypothesis
to check, not a recorded event, and nothing is stored from it.

- **Another event:** the estimated chance of another event of this case
  within 30 and within 7 days, counted from the date shown next to it.
- From 10 % within 30 days up, also **What** (the likely type), **Hours**
  and **Days** ("no clear pattern" when no hours or days stand out) and
  **Where**: the places the case has used, the likeliest first, and the
  distance from them within which most next events of similar cases
  happened.
- The reasons, **+** for and **−** against another event.
- **What followed:** when an event joined the case after the date of the
  forecast, it is shown so the two can be compared.
- **Show in the graph** opens the case with the possible next event drawn
  in (§6).

When links recorded since then give the case other events, a yellow note
says that the forecast holds for the case as it was. Forecasts are computed
by a separate job (Developer Guide §3.16), not while you work.

### 4.8 Possibly related events
Events that may belong to the same case although no person connects them,
for example a burglary and a speeding offence two minutes later nearby, a
phone scam and a parking ticket abroad for the courier's car, or several
harassment complaints traced to the same public Wi-Fi. The system finds them;
an analyst decides.

Each suggestion shows the other event (click its title to open it), the main
reasons for and against (**+** speaks for a link, **−** against it), the rare
words both descriptions share (a car model, a plate, an item) and the
**model estimate** in per cent. At most 5 suggestions are shown, from 30 %
up, the strongest first.

The estimate is a ranking score, not a probability that can be taken at face
value: on generated test data the model is too sure of itself, and of the
suggestions shown at 70–90 % about half were correct. Hover over the
estimate for this note.

- **Link…** opens a short form with a note prefilled from the reasons;
  **Link** records an ordinary event link (§4.5). The suggestion then
  disappears.
- **Dismiss…** asks for an optional reason; the pair is then hidden for
  everyone. **Undo** right after dismissing brings it back.

The suggestions are computed by a separate job (see the Developer Guide),
not while you work. The footer says when they were computed and from how
many recorded links the model learned. Events created after that have no
suggestions until the job runs again. Viewers see the suggestions but cannot
link or dismiss.

### 4.9 Danger zone
Deletes the event permanently. Click **Delete event**, then confirm with
**Delete** in the box that appears (or **Cancel**). Deletion cascades — all person-attachments and links referring to this
event are removed automatically, but the persons themselves survive.

**Close the panel** with the ✕ in its header or by clicking a different
marker.

---

## 5. Persons page

Navigate via the **Persons** link in the navbar.

![Persons page.](./images/user-guide/6.png)

- The table lists every person, with their citizenships, passport numbers
  and phones (all shown as chips), and — under their name — physical
  description in small grey text.
- The **search box** filters client-side across name, citizenship,
  passport number, and phone as you type.
- The counter next to the search shows how many rows match the filter
  out of the total.
- **Click a name** (▸) to expand the row. The expanded row shows the
  person's associations, possible associations suggested by the system
  and, for Analysts and Admins, **✎ Edit person**
  and the **Danger zone**. Click the name again (▾) to collapse it.
  **Show in graph** opens the person on the Graph page.
- **Delete person** in the danger zone removes the person after you
  confirm with **Delete**. This cascades: the person's event assignments
  and associations are removed as well.

### Associations between persons

An association records that two persons know each other. It has the same
meaning from both sides, so it appears in the expanded row of both persons.

Each association shows:

| Item       | Meaning                                                        |
|------------|----------------------------------------------------------------|
| Name       | The other person. Click it to jump to their row (the search filter is cleared if it hides them). |
| Type       | Family, partner, friend, accomplice, business contact, phone contact or other. |
| Confidence | 1 to 5 dots: 1 *Unconfirmed lead*, 2 *Weak*, 3 *Probable*, 4 *Strong*, 5 *Confirmed*. |
| Note       | Optional, max 500 characters — e.g. where the link comes from. |
| Date       | When the association was recorded. Hover it for the time of the last change. |

The list is sorted by confidence, strongest first. *No known associations.*
means none has been recorded yet.

**Add an association** (Analyst, Admin)
1. Type part of the other person's name under *Add association* and pick
   them from the suggestions. The person themselves and persons already
   associated with them are not offered.
2. Choose the type and the confidence (*3 — Probable* by default) and
   optionally write a note.
3. Click **Add**.

**Change** an association with ✎: edit the type, confidence or note in
place and click **Save**. The two persons cannot be changed — remove the
association and add a new one instead. If someone else changed it after
you started, you see *Someone changed this association in the meantime*;
click **Load latest version** and edit again.

**Remove** an association with ✕ and confirm with **Remove**.

Viewers see the associations but cannot change them.

### Possible associations

Under the recorded associations, **Possible associations** lists up to 10
persons who may know this person but have no association recorded. The
block is marked *Suggested by the system*: these are hypotheses, not data,
and nothing is stored until someone confirms one.

A person is suggested when the two share contacts. A contact counts if the
two are linked by a recorded association or were both *Suspect* or
*Perpetrator* in one event. Victims, witnesses, reporters and officers link
no one, so an officer who met hundreds of people does not make them look
connected. Persons who are already linked to this person — a recorded
association or a shared event as suspects or perpetrators — are not
suggested: you see them in the person's events anyway. Every suggestion says
why it was made:

- the **common contacts** (up to 5 are named) and how each of the two
  persons is linked to them, e.g. *Petr Němec — Eva Horák: offended together
  in 2 events; Jan Horák: friend (recorded)*;
- the **score** (Adamic–Adar). A common contact who knows few people adds
  more than one who knows many. Hover the score for the rule. The score
  orders the list; it is not a probability.

The suggestions are computed again every time the row is opened, so they
always reflect the current events and associations.

**Confirm** (Analyst, Admin): click **Confirm…**, choose the type and the
confidence, keep or edit the prepared note (it names the common contacts)
and click **Record association**. This records an ordinary association; it
appears in both persons' lists and in the audit log.

**Dismiss** (Analyst, Admin): click **Dismiss…**, optionally give a reason
(e.g. *different person with the same name*) and click **Dismiss**. The pair
is no longer suggested, for any user. **Undo** right after dismissing brings
the suggestion back. A dismissal is recorded in the audit log with your
name and the reason. An association can still be added by hand later.

Viewers see the suggestions and their reasons but cannot confirm or dismiss
them.

### Editing a person

Click **✎ Edit person** in the expanded row. The person dialog opens with
the current values; change them and click **Save**. The rules are the same
as when creating a person (below). As with events, if someone else saved
the person in the meantime you are asked to **Load latest version** first.

### Creating a person

Click **👤 New Person**.

| Field                | Notes                                                    |
|----------------------|----------------------------------------------------------|
| First name           | Required. Max 100 characters.                            |
| Last name            | Required. Max 100 characters.                            |
| Citizenships         | Multi-value. Type a value, press **Enter** or **comma**  |
|                      | to commit; **Backspace** in the empty field removes the  |
|                      | last chip; the **×** on a chip removes just that one.    |
| Passport numbers     | Same chip mechanics as citizenships; a pasted list       |
|                      | like `A123, B456` is split into separate chips. Max 10   |
|                      | numbers, 40 characters each.                             |
| Phone numbers        | Same chip mechanics as passport numbers. Max 10 numbers, |
|                      | 40 characters each.                                      |
| Physical description | Optional multi-line notes. Max 2000 characters.          |

Click **Create person**. On success the dialog closes and the new person
becomes immediately findable in the autocomplete on any event's detail
panel and in the Persons page.

---

## 6. Graph page

The Graph page draws events, persons and places as nodes and their
connections as lines, so you can see what connects a person to an event
or two events to each other.

### Opening the graph
- **Show in graph** under an event's title in the detail panel, or
  **Show place in graph** in its *Place* row.
- **Show in graph** in a person's expanded row on the Persons page.
- **Graph** in the navbar returns to the graph you had open. The first time
  it asks for a person to start from: type part of a name and pick one.

The page address contains the start node and the depth, so you can
bookmark it or send it to a colleague (they need their own account).

### Reading the graph
| Shape | Node |
|-------|------|
| Rectangle | Event, coloured by severity like the map pins |
| Circle | Person |
| Diamond | Place (events less than 50 m apart) |

| Line | Connection |
|------|------------|
| Involved in | A person's roles in an event |
| Linked to | Events marked as related (thicker) |
| Located at | An event at a place (thin) |
| Associated with | Persons who know each other; thicker = higher confidence |

- The node the graph was opened from has a thick white outline.
- A **+N** badge means N neighbours of the node are not on screen.
- Click a line to see what it means: the roles, the association type and
  confidence, or the note of a link.
- The legend in the corner can be folded with its header.

### Working with the graph
- **Depth** (1–3): how many steps from the start node are shown.
- **Click a node** to open its card with details and these buttons:
  - **Expand** (or double-click the node) adds the neighbours not on screen.
  - **Collapse** hides the neighbours that are connected only to this node.
  - **Center here** opens the graph again from this node.
  - **Find path to…** see below.
  - **Open** goes to the event on the map or the person on the Persons page.
- **Connections** in the card lists the node's lines on screen, by type:
  events with the person's roles, associated people with the type,
  confidence and note, linked events with the note, the place. Click a row
  to light up the line and the neighbour in amber (the graph moves to the
  neighbour if it is off screen); the card stays, so you can go through
  the connections one by one. The **→** at the end of a row, or a double
  click on it, opens the neighbour's card. Long lists show the first 10 and
  **Show all**.
- **Filters** in the toolbar hide node or line types; the graph itself does
  not change.
- **Predicted links** draws as pink dashed lines up to 10 suggested
  associations between persons on screen (the same as on the Persons page)
  and up to 10 possibly related events among the events on screen (the same
  as in the event panel, §4.8), the strongest first. They do not move the
  layout. Click a dashed line to see its reasons and score. Confirm or
  dismiss a person suggestion on the Persons page, an event suggestion in
  the event's panel on the Map page. The lines are updated when nodes are
  added to or removed from the graph.
- **Possible next events** draws the forecast of §4.7 for every case on screen
  that the model gives at least 10 % within 30 days (at most 10): a dashed,
  empty box with the likely type and the chance, joined by a dashed line to
  the latest event of the case on screen. Click it for the hours, places and
  what followed. It is a hypothesis: it cannot be expanded, and it takes no
  part in paths or the layout.
- **Fit** shows the whole graph, **Re-layout** arranges it again,
  **Export PNG** saves the whole graph as a picture.
- `Esc` closes the card (and clears the lit connection) or cancels picking
  the end of a path.

### Finding a path
1. Click the first node and then **Find path to…**.
2. Optionally, in the bar at the top:
   - **Max length** — 2, 4 (default) or 6 steps. One step is one line in
     the graph: *person – event – person* is 2 steps.
   - **Ignore places and officers** — the path does not go through places
     or through people who are only police officers in their events. Both
     connect many unrelated cases, so a path through them often means
     little. The two ends you picked are always allowed.
3. Click the second node, or search a person by name in the bar (they do
   not have to be on screen).
4. The shortest connection is highlighted and everything else is dimmed.
   The bar shows the number of steps; **Clear path** removes the highlight.

*No connection within 4 steps.* means there is none that short (with the
options you chose); try a longer one or clear *Ignore places and officers*.

### Large graphs
- A graph opens with at most 150 nodes, the nearest ones. If more were
  found, a banner says *The graph was cut to 150 nodes*. Lower the depth or
  start from a more specific node.
- At most 300 nodes fit on screen. *Too many nodes on screen* asks you to
  collapse something or center on another node.
- *The graph around this node is too large, reduce the depth.* means the
  server gave up after 5 seconds.

The graph only shows data. Viewers see it the same way; to change
anything, **Open** the event or person.

---

## 7. Statistics page
An overview of the data, open to every role. **From** and **To** (dates,
both included) with **Apply** limit the event figures to a period; **All
time** removes the limit.

- **Tiles:** events (in the period), persons, places, event links and
  associations (always the whole database).
- **Events by type** and **by severity**, as bars with counts.
- **Events per month:** one column per calendar month (UTC), empty months
  included. Hover over a column for its month and count.
- **Hotspots:** the 10 places with most events in the period and their most
  common type. **Map** opens the map at that place.
- **Most connected persons** (whole database): the 10 persons with the
  highest **degree**, the number of events they take part in (in any role
  but officer) plus their recorded associations. **Person** opens the person
  on the Persons page, **Graph** their neighbourhood. Persons with the same
  name are different persons; check before drawing conclusions.
- **Connected components** (whole database): groups of events and persons
  joined by roles (not officer), event links and associations. Shared
  places do not join. The table shows how many groups there are of each
  size and what share of all events and persons they hold. Single nodes are
  events with nobody and no links, or persons with no events and no
  associations.

## 8. Understanding what you see on first launch

The app ships with **seeded demo data** in Development mode: around 50
persons and 30 events spread across Prague, Kyiv, Lviv, and Berlin, plus
some role assignments, links between events and relationships between
persons. Some events happened at the same place as an earlier one. This is regenerated
deterministically from a fixed random seed, so everyone testing the app
sees the same picture. If the database is empty the first `dotnet run`
inserts the demo data automatically.
---

## 9. Troubleshooting

**"I don't see any pins."**
- Zoom out — you may be looking at an empty region.
- Check the top-right corner: if a red banner reads *"Could not load
  events"* the backend isn't reachable. See the README's Setup section
  for the run order.

**"The autocomplete finds no one."**
- The person doesn't exist yet — use **New Person**.
- Or the substring you typed doesn't match. Try the last name only.

**"My time shows up wrong on the pin."**
- All times are stored in UTC on the server and rendered in your
  browser's local time in the European `dd.mm.yyyy HH:mm` format.
  If your machine's time zone is misconfigured, the display will be
  off — fix it in your OS settings.
- Dates are typed the same way, day first, whatever the language of the browser:
  `05.03.2026` (also `5.3.2026` or `5/3/2026`), times as `hh:mm` with 24 hours. The
  button in a date field opens the calendar.

**"I created an event but the pin is in the wrong spot."**
- Open the event, click **✎ Edit** and correct the latitude and longitude.
  The event moves to the place at its new position (see [4.2 Places](#42-places)).

**"Saving says someone changed it in the meantime."**
- Another user saved the same record after you opened it. Nothing was
  overwritten. Click **Load latest version**, redo your change and save.