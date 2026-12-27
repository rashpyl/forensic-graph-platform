using System.Globalization;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Locations;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.DataGenerator;

/// <summary>
/// Builds a synthetic dataset shaped like a criminal network. The result depends
/// only on the event count and the seed.
/// <list type="bullet">
/// <item>Crews of 3–8 people commit ~60 % of the events together; how active a crew is follows a power law.</item>
/// <item>Associations inside a crew are recorded, except ~30 % (<see cref="HiddenReason.Unrecorded"/>; the share is
/// <see cref="DefaultRecordedShare"/> and can be lowered for sensitivity experiments) and every
/// association of a late joiner (<see cref="HiddenReason.LateJoiner"/>), who appears only in the last 30–120 days.</item>
/// <item>Noise: associations between people outside crews (and some between a crew member and an outsider),
/// a second offender in some independent events, an outsider in some crew events, links between unrelated events.</item>
/// <item>Repeat offenders with power-law activity, one-time offenders, civilians as victims, witnesses and
/// reporters, officers.</item>
/// <item>Eight cities with hot spots; locations are assigned with the 50 m rule in creation order, as the application does.</item>
/// <item>Series: crew events of one type within 300 m of each other, every 7–21 days.</item>
/// <item>Days and hours are drawn in the city's local time and stored in UTC; nothing is created after <see cref="PeriodEnd"/>.</item>
/// </list>
/// </summary>
public static partial class DatasetGenerator
{
    public const int PeriodDays = 730;
    public static readonly DateTime PeriodEnd = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private const int EventsPerCrew = 40;
    private const double CrewEventShare = 0.6;
    private const double LateJoinerShare = 0.3;

    /// <summary>Share of crew associations (apart from late joiners') that are recorded by default.</summary>
    public const double DefaultRecordedShare = 0.7;
    private const double DefaultUnrecordedShare = 0.3;
    private const double SeriesShare = 0.5;
    private const double SeriesLinkShare = 0.5;
    private const double PreferredTypeShare = 0.7;
    private const double OutsiderShare = 0.1;
    private const double RepeatOffenderShare = 0.7;
    private const double OneTimeOffenderShare = 0.2;
    private const double SecondOffenderShare = 0.15;
    private const double OfficerShare = 0.15;
    private const double HotSpotShare = 0.4;
    private const double PersonsPerEvent = 1.5;
    private const double RepeatOffendersPerPerson = 0.1;
    private const double CrewMemberNoiseShare = 0.2;
    private const double SameCityNoiseShare = 0.8;
    private const double AssociationNoteShare = 0.6;
    private const double ParetoAlpha = 2;
    private const double MaxActivity = 8;
    private const double HotSpotMeters = 20;
    private const double SeriesMeters = 300;
    private const double MetersPerDegree = 111_320;

    public static DateTime PeriodStart => PeriodEnd.AddDays(-PeriodDays);

    /// <param name="eventCount">Number of events.</param>
    /// <param name="seed">Random seed.</param>
    /// <param name="officers">
    /// Whether police officers take part in events. Leaving them out changes nothing else
    /// in the dataset.
    /// </param>
    /// <param name="recordedShare">
    /// Share of crew associations (apart from late joiners') that are recorded; the rest are
    /// hidden as <see cref="HiddenReason.Unrecorded"/>. Changing it changes only which crew
    /// associations are recorded: events, persons, noise and links stay the same. A lower
    /// share records a subset of the associations recorded at a higher one.
    /// </param>
    /// <param name="chains">
    /// Event chains for event-link prediction (<see cref="EventChainOptions"/>), or
    /// <c>null</c> for none. Chains are added on top of the <paramref name="eventCount"/>
    /// events from a random generator of their own: the events, persons, associations and
    /// links of the dataset without chains stay the same; only the 50 m rule may merge a
    /// few of its places with places of chain events.
    /// </param>
    public static SyntheticDataset Generate(
        int eventCount,
        int seed,
        bool officers = true,
        double recordedShare = DefaultRecordedShare,
        EventChainOptions? chains = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(eventCount, GeneratorArguments.MinEvents);
        ArgumentOutOfRangeException.ThrowIfNegative(recordedShare);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(recordedShare, 1);
        if (chains is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(chains.LinkRecordedShare);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(chains.LinkRecordedShare, 1);
        }

        return new Builder(eventCount, seed, officers, recordedShare, chains).Build();
    }

    private sealed partial class Builder(
        int eventCount, int seed, bool officers, double recordedShare, EventChainOptions? chainOptions)
    {
        private readonly Random _rng = new(seed);

        /// <summary>A crew pair is left unrecorded when its draw is below this value.</summary>
        private double UnrecordedThreshold =>
            recordedShare == DefaultRecordedShare ? DefaultUnrecordedShare : 1 - recordedShare;
        private readonly List<Draft> _drafts = new();
        private readonly List<Crew> _crews = new();
        private readonly List<SeriesPlan> _series = new();
        private readonly List<(Draft From, Draft To)> _seriesLinks = new();
        private readonly Dictionary<City, WeightedPicker<Slot>> _offenders = new();
        private readonly Dictionary<City, Deck<Slot>> _civilians = new();
        private readonly Dictionary<City, Deck<Slot>> _officers = new();
        private readonly Dictionary<City, WeightedPicker<Place>> _hotSpots = new();

        public SyntheticDataset Build()
        {
            CreateCrews();
            CreatePools();
            PlanCrewEvents();
            PlanIndependentEvents();
            if (chainOptions is not null)
            {
                PlanChains(chainOptions);
            }

            return Materialize();
        }

        private void CreateCrews()
        {
            var count = Math.Max(1, eventCount / EventsPerCrew);
            for (var id = 1; id <= count; id++)
            {
                var city = _rng.Pick(Catalog.Cities);
                var size = _rng.Next(3, 9);
                var members = Enumerable.Range(0, size)
                    .Select(_ => new Slot(NewId(), city, SlotKind.CrewMember))
                    .ToList();
                var crew = new Crew(id, city, Catalog.CrewTypes.Next(_rng), members, Activity());
                members.ForEach(m => m.Crew = crew);
                _crews.Add(crew);
            }
        }

        /// <summary>
        /// Repeat offenders, officers, civilians and hot spots per city. Civilians are sized
        /// so that the total number of persons comes out at about 1.5 per event.
        /// </summary>
        private void CreatePools()
        {
            var cities = Catalog.Cities.Length;
            var targetPersons = (int)(eventCount * PersonsPerEvent);
            var crewMembers = _crews.Sum(c => c.Members.Count);
            var oneTimeOffenders = (int)(eventCount * (1 - CrewEventShare) * OneTimeOffenderShare);
            var offendersPerCity = Math.Max(2, (int)(targetPersons * RepeatOffendersPerPerson) / cities);
            var officersPerCity = Math.Max(1, eventCount / 2000);
            var civiliansPerCity = Math.Max(
                3, ((targetPersons - crewMembers - oneTimeOffenders) / cities) - offendersPerCity - officersPerCity);
            var hotSpotsPerCity = Math.Max(2, eventCount / 480);

            foreach (var city in Catalog.Cities)
            {
                _offenders[city] = new WeightedPicker<Slot>(Enumerable.Range(0, offendersPerCity)
                    .Select(_ => (new Slot(NewId(), city, SlotKind.Offender), Activity()))
                    .ToList());
                _officers[city] = new Deck<Slot>(Enumerable.Range(0, officersPerCity)
                    .Select(_ => new Slot(NewId(), city, SlotKind.Officer))
                    .ToList(), _rng);
                _civilians[city] = new Deck<Slot>(Enumerable.Range(0, civiliansPerCity)
                    .Select(_ => new Slot(NewId(), city, SlotKind.Civilian))
                    .ToList(), _rng);
                _hotSpots[city] = new WeightedPicker<Place>(Enumerable.Range(0, hotSpotsPerCity)
                    .Select(_ => (RandomPlace(city), Activity()))
                    .ToList());
            }
        }

        /// <summary>
        /// Every crew gets at least as many events as it has members, the rest goes by
        /// activity. A deck hands out the members, so each of them appears. A late joiner
        /// appears only in 2–4 events after joining; series and ordinary events leave them out.
        /// </summary>
        private void PlanCrewEvents()
        {
            var minimum = _crews.Sum(c => c.Members.Count);
            var total = Math.Clamp((int)Math.Round(eventCount * CrewEventShare), minimum, eventCount);
            var quotas = _crews.ToDictionary(c => c.Id, c => c.Members.Count);
            var picker = new WeightedPicker<Crew>(_crews.Select(c => (c, c.Activity)));
            for (var i = minimum; i < total; i++)
            {
                quotas[picker.Next(_rng).Id]++;
            }

            foreach (var crew in _crews)
            {
                var remaining = quotas[crew.Id];
                if (crew.Members.Count >= 4 && _rng.Chance(LateJoinerShare))
                {
                    crew.LateJoiner = crew.Members[^1];
                    crew.LateJoiner.JoinedAt = PeriodEnd.AddDays(-_rng.Next(30, 121));
                }

                var deck = new Deck<Slot>(crew.Members.Where(m => m != crew.LateJoiner), _rng);
                if (crew.LateJoiner is { JoinedAt: { } joinedAt } joiner)
                {
                    var count = Math.Min(_rng.Next(2, 5), remaining - 1);
                    for (var k = 0; k < count; k++)
                    {
                        AddCrewEvent(crew, CrewType(crew), RandomTime(crew.City, joinedAt, PeriodEnd), PickPlace(crew.City),
                            deck, _rng.Next(1, 3), joiner);
                    }

                    remaining -= count;
                }

                if (remaining >= 3 && _rng.Chance(SeriesShare))
                {
                    remaining -= AddSeries(crew, deck, Math.Min(_rng.Next(3, 9), remaining));
                }

                for (var k = 0; k < remaining; k++)
                {
                    AddCrewEvent(crew, CrewType(crew), RandomTime(crew.City, PeriodStart, PeriodEnd), PickPlace(crew.City),
                        deck, _rng.Next(2, 4));
                }
            }
        }

        /// <summary>
        /// A series on local days 1 to <see cref="PeriodDays"/> − 1, so that every event
        /// lies inside the period in UTC whatever the city's offset.
        /// </summary>
        private int AddSeries(Crew crew, Deck<Slot> deck, int length)
        {
            var series = new SeriesPlan(_series.Count + 1, crew, crew.PreferredType);
            var interval = _rng.Next(7, 22);
            var firstDay = 1 + _rng.Next(PeriodDays - 1 - (interval * (length - 1)));
            var anchor = RandomPlace(crew.City);
            Draft? previous = null;
            for (var k = 0; k < length; k++)
            {
                var day = PeriodStart.AddDays(firstDay + (k * interval));
                var place = Near(anchor, SeriesMeters, $"{anchor.Street} {_rng.Next(1, 120)}, {crew.City.Name}");
                var draft = AddCrewEvent(crew, series.Type, AtRandomHour(crew.City, day), place, deck, _rng.Next(2, 4));
                draft.InSeries = true;
                series.Events.Add(draft);
                if (previous is not null && _rng.Chance(SeriesLinkShare))
                {
                    _seriesLinks.Add((previous, draft));
                }

                previous = draft;
            }

            _series.Add(series);
            return length;
        }

        private Draft AddCrewEvent(
            Crew crew,
            EventType type,
            DateTime occurredAt,
            Place place,
            Deck<Slot> deck,
            int fromDeck,
            Slot? joiner = null)
        {
            var draft = NewDraft(type, crew.City, place, occurredAt);
            if (joiner is not null)
            {
                draft.Add(joiner, OffenderRole());
            }

            var added = 0;
            for (var attempt = 0; added < fromDeck && attempt < fromDeck * 3; attempt++)
            {
                if (draft.Add(deck.Draw(_rng), OffenderRole()))
                {
                    added++;
                }
            }

            if (_rng.Chance(OutsiderShare))
            {
                draft.Add(_offenders[crew.City].Next(_rng), EventRole.Suspect);
            }

            AddBystanders(draft);
            crew.Events.Add(draft);
            return draft;
        }

        private void PlanIndependentEvents()
        {
            var count = eventCount - _drafts.Count;
            for (var i = 0; i < count; i++)
            {
                var city = _rng.Pick(Catalog.Cities);
                var draft = NewDraft(
                    Catalog.EventTypes.Next(_rng), city, PickPlace(city), RandomTime(city, PeriodStart, PeriodEnd));
                var roll = _rng.NextDouble();
                if (roll < RepeatOffenderShare)
                {
                    draft.Add(_offenders[city].Next(_rng), OffenderRole());
                }
                else if (roll < RepeatOffenderShare + OneTimeOffenderShare)
                {
                    draft.Add(new Slot(NewId(), city, SlotKind.Offender), OffenderRole());
                }

                if (draft.Participants.Count > 0 && _rng.Chance(SecondOffenderShare))
                {
                    draft.Add(_offenders[city].Next(_rng), OffenderRole());
                }

                AddBystanders(draft);
            }
        }

        private void AddBystanders(Draft draft)
        {
            var count = draft.Participants.Count >= 3 ? 1 : _rng.Next(1, 3);
            for (var i = 0; i < count; i++)
            {
                draft.Add(_civilians[draft.City].Draw(_rng), Catalog.BystanderRoles.Next(_rng));
            }

            if (_rng.Chance(OfficerShare))
            {
                // Drawn even without officers, so that the random sequence and the rest of the dataset stay the same.
                var officer = _officers[draft.City].Draw(_rng);
                if (officers)
                {
                    draft.Add(officer, EventRole.Officer);
                }
            }
        }

        private SyntheticDataset Materialize()
        {
            var locations = new LocationIndex();
            var events = new List<CrimeEvent>(_drafts.Count);
            var participants = new List<EventPerson>();
            var persons = new List<Person>();
            var seen = new List<Slot>();

            // Persons of chain events: kept out of the noise associations below.
            var chainPersons = new List<Slot>();
            var together = new Dictionary<(Guid A, Guid B), (DateTime Occurred, DateTime Created)>();

            // The application assigns locations as events are created, so do it in that order.
            foreach (var draft in _drafts.OrderBy(d => d.CreatedAt).ThenBy(d => d.Id))
            {
                var place = draft.Place;
                var crimeEvent = CrimeEvent.Create(
                    draft.Id, Title(draft), draft.Type, Description(draft), place.Address, draft.OccurredAt,
                    Severity(draft.Type), place.Latitude, place.Longitude, draft.CreatedAt);
                crimeEvent.AttachTo(locations.Resolve(place.Latitude, place.Longitude, place.Address, draft.CreatedAt, NewId));
                events.Add(crimeEvent);
                AddParticipants(draft, seen);
                RecordCrewmates(draft, together);
            }

            // Chain events come second and with ids from the chain generator, so the events,
            // places and persons above are exactly those of a dataset without chains. A chain
            // event joins a place only if that place existed when the event was entered.
            foreach (var draft in _chainDrafts.OrderBy(d => d.CreatedAt).ThenBy(d => d.Id))
            {
                var place = draft.Place;
                var crimeEvent = CrimeEvent.Create(
                    draft.Id, draft.PresetTitle!, draft.Type, draft.PresetDescription!, place.Address, draft.OccurredAt,
                    draft.PresetSeverity!.Value, place.Latitude, place.Longitude, draft.CreatedAt);
                crimeEvent.AttachTo(locations.Resolve(
                    place.Latitude, place.Longitude, place.Address, draft.CreatedAt, () => NewId(_chain),
                    usable: l => l.CreatedAt <= draft.CreatedAt));
                events.Add(crimeEvent);
                AddParticipants(draft, chainPersons);
            }

            void AddParticipants(Draft draft, List<Slot> firstSeen)
            {
                foreach (var (slot, role) in draft.Participants)
                {
                    if (slot.FirstSeen is null)
                    {
                        slot.FirstSeen = draft.CreatedAt;
                        firstSeen.Add(slot);
                        persons.Add(CreatePerson(slot));
                    }

                    participants.Add(EventPerson.Create(draft.Id, slot.Id, role, draft.CreatedAt));
                }
            }

            var (associations, hidden, noise) = CreateAssociations(seen, together);
            var truth = new GroundTruth(
                seed,
                eventCount,
                PeriodStart,
                PeriodEnd,
                _crews.Select(c => new CrewTruth(
                    c.Id,
                    c.City.Name,
                    c.PreferredType,
                    c.Members.Select(m => new CrewMember(m.Id, m.JoinedAt)).ToList(),
                    c.Events.OrderBy(e => e.OccurredAt).ThenBy(e => e.Id).Select(e => e.Id).ToList())).ToList(),
                hidden,
                noise,
                _series.Select(s => new SeriesTruth(s.Id, s.Crew.Id, s.Type, s.Events.Select(e => e.Id).ToList())).ToList(),
                seen.Where(s => s.Kind == SlotKind.Officer).Select(s => s.Id).ToList(),
                recordedShare == DefaultRecordedShare ? null : recordedShare)
            {
                EventChains = chainOptions is null ? null : _chains.Select(c => c.ToTruth()).ToList(),
                Decoys = chainOptions is null ? null : _decoys.ToList(),
                EventLinkRecordedShare = chainOptions?.LinkRecordedShare,
            };

            var links = CreateLinks();
            links.AddRange(CreateChainLinks(links));
            return new SyntheticDataset(persons, locations.All, events, participants, links, associations, truth);
        }

        private static void RecordCrewmates(
            Draft draft,
            Dictionary<(Guid A, Guid B), (DateTime Occurred, DateTime Created)> together)
        {
            var members = draft.Participants.Select(p => p.Person).Where(s => s.Crew is not null).ToList();
            for (var i = 0; i < members.Count; i++)
            {
                for (var j = i + 1; j < members.Count; j++)
                {
                    if (members[i].Crew != members[j].Crew)
                    {
                        continue;
                    }

                    var key = PersonAssociation.OrderPair(members[i].Id, members[j].Id);
                    together[key] = together.TryGetValue(key, out var known)
                        ? (Min(known.Occurred, draft.OccurredAt), Min(known.Created, draft.CreatedAt))
                        : (draft.OccurredAt, draft.CreatedAt);
                }
            }
        }

        private (List<PersonAssociation> Recorded, List<HiddenAssociation> Hidden, List<NoiseAssociation> Noise) CreateAssociations(
            List<Slot> seen,
            Dictionary<(Guid A, Guid B), (DateTime Occurred, DateTime Created)> together)
        {
            var recorded = new List<PersonAssociation>();
            var hidden = new List<HiddenAssociation>();
            var noise = new List<NoiseAssociation>();
            var taken = new HashSet<(Guid A, Guid B)>();

            foreach (var crew in _crews)
            {
                if (crew.Members.Any(m => m.FirstSeen is null))
                {
                    throw new InvalidOperationException($"A member of crew {crew.Id} never appears in an event.");
                }

                for (var i = 0; i < crew.Members.Count; i++)
                {
                    for (var j = i + 1; j < crew.Members.Count; j++)
                    {
                        var (a, b) = (crew.Members[i], crew.Members[j]);
                        var key = PersonAssociation.OrderPair(a.Id, b.Id);
                        taken.Add(key);
                        var type = Catalog.CrewAssociations.Next(_rng);
                        DateTime? firstTogether = together.TryGetValue(key, out var met) ? met.Occurred : null;
                        if (a == crew.LateJoiner || b == crew.LateJoiner)
                        {
                            hidden.Add(new HiddenAssociation(key.A, key.B, crew.Id, type, HiddenReason.LateJoiner, firstTogether));
                        }
                        else
                        {
                            // One draw decides for every share, so a lower share hides a superset of
                            // the pairs hidden by default. The values of a recorded association come from
                            // the main generator exactly when the default share records it; otherwise from
                            // a generator seeded with the pair. The main random sequence is therefore the
                            // same for every share, and nothing generated later changes.
                            var draw = _rng.NextDouble();
                            var recordedByDefault = draw >= DefaultUnrecordedShare;
                            var isRecorded = draw >= UnrecordedThreshold;
                            if (recordedByDefault || isRecorded)
                            {
                                var values = recordedByDefault ? _rng : PairRandom(key);
                                var createdAt = firstTogether is null
                                    ? Later(a, b).AddDays(values.Next(1, 31))
                                    : met.Created.AddHours(values.Next(1, 73));
                                var confidence = values.Next(2, 6);
                                if (isRecorded)
                                {
                                    recorded.Add(PersonAssociation.Create(
                                        a.Id, b.Id, type, confidence, AssociationNote(key, type), Capped(createdAt)));
                                    continue;
                                }
                            }

                            hidden.Add(new HiddenAssociation(key.A, key.B, crew.Id, type, HiddenReason.Unrecorded, firstTogether));
                        }
                    }
                }
            }

            // Noise: family, friends and phone contacts that have nothing to do with a crew.
            var crewMembers = seen.Where(s => s.Kind == SlotKind.CrewMember).ToList();
            var outsiders = seen.Where(s => s.Kind is SlotKind.Offender or SlotKind.Civilian).ToList();
            var outsidersByCity = outsiders.GroupBy(s => s.City).ToDictionary(g => g.Key, g => g.ToList());
            var target = eventCount / 10;
            var added = 0;
            for (var attempt = 0; added < target && outsiders.Count > 1 && attempt < target * 20; attempt++)
            {
                var a = crewMembers.Count > 0 && _rng.Chance(CrewMemberNoiseShare)
                    ? _rng.Pick(crewMembers)
                    : _rng.Pick(outsiders);
                var b = _rng.Chance(SameCityNoiseShare) && outsidersByCity.TryGetValue(a.City, out var local)
                    ? _rng.Pick(local)
                    : _rng.Pick(outsiders);
                var key = PersonAssociation.OrderPair(a.Id, b.Id);
                if (a == b || !taken.Add(key))
                {
                    continue;
                }

                var type = Catalog.BackgroundAssociations.Next(_rng);
                recorded.Add(PersonAssociation.Create(
                    a.Id, b.Id, type, _rng.Next(1, 6), AssociationNote(key, type),
                    Capped(Later(a, b).AddHours(_rng.Next(1, 24 * 30)))));
                noise.Add(new NoiseAssociation(key.A, key.B, type));
                added++;
            }

            return (recorded, hidden, noise);
        }

        /// <summary>
        /// A note from the templates for the type, or none. It comes from a generator seeded
        /// with the pair, so adding notes did not change any other value of a dataset.
        /// </summary>
        /// <summary>
        /// A generator seeded with the pair, for values that must not use the main sequence
        /// (see <see cref="CreateAssociations"/>).
        /// </summary>
        private static Random PairRandom((Guid A, Guid B) pair) =>
            new(BitConverter.ToInt32(pair.A.ToByteArray()) ^ BitConverter.ToInt32(pair.B.ToByteArray()) ^ 0x5EED);

        private static string? AssociationNote((Guid A, Guid B) pair, AssociationType type)
        {
            var rng = new Random(BitConverter.ToInt32(pair.A.ToByteArray()) ^ BitConverter.ToInt32(pair.B.ToByteArray()));
            return Catalog.AssociationNotes.TryGetValue(type, out var notes) && rng.Chance(AssociationNoteShare)
                ? rng.Pick(notes)
                : null;
        }

        /// <summary>Some consecutive events of a series, plus false leads between unrelated events in one city.</summary>
        private List<EventLink> CreateLinks()
        {
            var links = new List<EventLink>();
            var linked = new HashSet<(Guid A, Guid B)>();

            void Add(Draft from, Draft to, string note)
            {
                if (from != to && linked.Add(PersonAssociation.OrderPair(from.Id, to.Id)))
                {
                    var createdAt = Max(from.CreatedAt, to.CreatedAt).AddHours(_rng.Next(1, 73));
                    links.Add(EventLink.Create(from.Id, to.Id, note, Capped(createdAt)));
                }
            }

            foreach (var (from, to) in _seriesLinks)
            {
                Add(from, to, "Same modus operandi.");
            }

            var byCity = _drafts.GroupBy(d => d.City).ToDictionary(g => g.Key, g => g.ToList());
            for (var i = 0; i < eventCount / 100; i++)
            {
                var x = _rng.Pick(_drafts);
                var y = _rng.Pick(byCity[x.City]);
                var (from, to) = x.OccurredAt <= y.OccurredAt ? (x, y) : (y, x);
                Add(from, to, "Possible connection, not confirmed.");
            }

            return links;
        }

        /// <summary>
        /// Personal details come from a generator seeded with the person's id, so leaving
        /// officers out does not change anyone else's name or phone.
        /// </summary>
        private static Person CreatePerson(Slot slot)
        {
            var rng = new Random(BitConverter.ToInt32(slot.Id.ToByteArray()));
            var (firstNames, lastNames) = Catalog.Names[slot.City.Culture];
            var country = rng.Chance(0.9) ? slot.City.Country : rng.Pick(Catalog.Countries);
            string[] passports = rng.Chance(0.5) ? [$"{country}{rng.Next(1_000_000, 10_000_000)}"] : [];
            string[] phones = slot.Kind != SlotKind.Officer && rng.Chance(0.7)
                ? [$"{slot.City.PhonePrefix} {rng.Next(100, 1000)} {rng.Next(100, 1000)} {rng.Next(100, 1000)}"]
                : [];
            var physical = slot.Kind is SlotKind.CrewMember or SlotKind.Offender && rng.Chance(0.5)
                ? $"Approx. {rng.Next(160, 196)} cm, {rng.Pick(Catalog.Builds)}."
                : null;
            return Person.Create(
                slot.Id, rng.Pick(firstNames), rng.Pick(lastNames), [country], passports, phones, physical,
                slot.FirstSeen!.Value);
        }

        private string Title(Draft draft) => _rng.Pick(Catalog.Titles[draft.Type]);

        private string Description(Draft draft)
        {
            var localTime = TimeZoneInfo.ConvertTimeFromUtc(draft.OccurredAt, draft.City.TimeZone);
            var text = _rng.Pick(Catalog.Descriptions[draft.Type])
                .Replace("{street}", draft.Place.Street, StringComparison.Ordinal)
                .Replace("{city}", draft.City.Name, StringComparison.Ordinal)
                .Replace("{time}", localTime.ToString("HH:mm", CultureInfo.InvariantCulture), StringComparison.Ordinal);
            return draft.InSeries && _rng.Chance(0.6) ? $"{text} {_rng.Pick(Catalog.SeriesNotes)}" : text;
        }

        private int Severity(EventType type)
        {
            var (min, max) = Catalog.Severity[type];
            return _rng.Next(min, max + 1);
        }

        /// <summary>
        /// How often a crew, a repeat offender or a hot spot comes up: Pareto, capped so
        /// the busiest is at most <see cref="MaxActivity"/> times the quietest.
        /// </summary>
        private double Activity() => Math.Min(_rng.Pareto(ParetoAlpha), MaxActivity);

        private EventType CrewType(Crew crew) =>
            _rng.Chance(PreferredTypeShare) ? crew.PreferredType : Catalog.EventTypes.Next(_rng);

        private EventRole OffenderRole() => _rng.Chance(0.5) ? EventRole.Suspect : EventRole.Perpetrator;

        /// <summary>
        /// The event is reported and entered 10 minutes to 48 hours after it happened, but
        /// not after <see cref="PeriodEnd"/>.
        /// </summary>
        private Draft NewDraft(EventType type, City city, Place place, DateTime occurredAt)
        {
            var createdAt = Capped(occurredAt.AddMinutes(_rng.Next(10, 48 * 60)));
            var draft = new Draft(NewId(), type, city, place, occurredAt, createdAt);
            _drafts.Add(draft);
            return draft;
        }

        /// <summary>
        /// A UTC moment in [<paramref name="from"/>, <paramref name="to"/>). The day and the
        /// hour are drawn in the city's local time, weighted by weekday and hour, so a busy
        /// Friday evening is a Friday evening in that city.
        /// </summary>
        private DateTime RandomTime(City city, DateTime from, DateTime to)
        {
            var firstDay = TimeZoneInfo.ConvertTimeFromUtc(from, city.TimeZone).Date;
            var lastDay = TimeZoneInfo.ConvertTimeFromUtc(to, city.TimeZone).Date;
            var days = (int)(lastDay - firstDay).TotalDays + 1;
            var busiest = Catalog.WeekdayWeights.Max();
            while (true)
            {
                var day = firstDay.AddDays(_rng.Next(days));
                if (_rng.NextDouble() * busiest >= Catalog.WeekdayWeights[(int)day.DayOfWeek])
                {
                    continue;
                }

                var time = AtRandomHour(city, day);
                if (time >= from && time < to)
                {
                    return time;
                }
            }
        }

        /// <summary>A weighted hour and a minute of a local calendar day, converted to UTC.</summary>
        private DateTime AtRandomHour(City city, DateTime localDay) => AtRandomHour(city, localDay, _rng);

        private static DateTime AtRandomHour(City city, DateTime localDay, Random rng)
        {
            var local = DateTime.SpecifyKind(localDay.Date, DateTimeKind.Unspecified)
                .AddHours(Catalog.Hours.Next(rng))
                .AddMinutes(rng.Next(60));
            if (city.TimeZone.IsInvalidTime(local))
            {
                // The hour skipped when clocks go forward in spring.
                local = local.AddHours(1);
            }

            return TimeZoneInfo.ConvertTimeToUtc(local, city.TimeZone);
        }

        private Place PickPlace(City city) =>
            _rng.Chance(HotSpotShare) ? Near(_hotSpots[city].Next(_rng), HotSpotMeters, address: null) : RandomPlace(city);

        private Place RandomPlace(City city) => RandomPlace(city, _rng);

        private static Place RandomPlace(City city, Random rng, double radiusShare = 1)
        {
            var distance = city.RadiusDegrees * radiusShare * Math.Sqrt(rng.NextDouble());
            var angle = rng.NextDouble() * 2 * Math.PI;
            var latitude = city.Latitude + (distance * Math.Sin(angle));
            var longitude = city.Longitude + (distance * Math.Cos(angle) / Math.Cos(city.Latitude * Math.PI / 180));
            var street = rng.Pick(city.Streets);
            return new Place(
                Math.Round(latitude, 6), Math.Round(longitude, 6), street, $"{street} {rng.Next(1, 120)}, {city.Name}");
        }

        /// <summary>A point up to <paramref name="maxMeters"/> from the anchor, on the same street.</summary>
        private Place Near(Place anchor, double maxMeters, string? address) => Near(anchor, maxMeters, address, _rng);

        private static Place Near(Place anchor, double maxMeters, string? address, Random rng)
        {
            var meters = maxMeters * Math.Sqrt(rng.NextDouble());
            var angle = rng.NextDouble() * 2 * Math.PI;
            var latitude = anchor.Latitude + (meters * Math.Sin(angle) / MetersPerDegree);
            var longitude = anchor.Longitude
                + (meters * Math.Cos(angle) / (MetersPerDegree * Math.Cos(anchor.Latitude * Math.PI / 180)));
            return anchor with
            {
                Latitude = Math.Round(latitude, 6),
                Longitude = Math.Round(longitude, 6),
                Address = address ?? anchor.Address,
            };
        }

        /// <summary>A version 4 GUID taken from the seeded generator, so ids repeat with the seed.</summary>
        private Guid NewId() => NewId(_rng);

        private static Guid NewId(Random rng)
        {
            Span<byte> bytes = stackalloc byte[16];
            rng.NextBytes(bytes);
            bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40);
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
            return new Guid(bytes);
        }

        private static DateTime Capped(DateTime createdAt) => Min(createdAt, PeriodEnd);

        private static DateTime Later(Slot a, Slot b) => Max(a.FirstSeen!.Value, b.FirstSeen!.Value);

        private static DateTime Min(DateTime a, DateTime b) => a <= b ? a : b;

        private static DateTime Max(DateTime a, DateTime b) => a >= b ? a : b;
    }

    private enum SlotKind
    {
        CrewMember,
        Offender,
        Civilian,
        Officer,
    }

    /// <summary>A person before it becomes a <see cref="Person"/>: only people who appear in an event are created.</summary>
    private sealed class Slot(Guid id, City city, SlotKind kind)
    {
        public Guid Id { get; } = id;
        public City City { get; } = city;
        public SlotKind Kind { get; } = kind;
        public Crew? Crew { get; set; }
        public DateTime? JoinedAt { get; set; }
        public DateTime? FirstSeen { get; set; }
    }

    private sealed class Crew(int id, City city, EventType preferredType, List<Slot> members, double activity)
    {
        public int Id { get; } = id;
        public City City { get; } = city;
        public EventType PreferredType { get; } = preferredType;
        public IReadOnlyList<Slot> Members { get; } = members;
        public double Activity { get; } = activity;
        public Slot? LateJoiner { get; set; }
        public List<Draft> Events { get; } = new();
    }

    private sealed class SeriesPlan(int id, Crew crew, EventType type)
    {
        public int Id { get; } = id;
        public Crew Crew { get; } = crew;
        public EventType Type { get; } = type;
        public List<Draft> Events { get; } = new();
    }

    /// <summary>An event before it becomes a <see cref="CrimeEvent"/>.</summary>
    private sealed class Draft(Guid id, EventType type, City city, Place place, DateTime occurredAt, DateTime createdAt)
    {
        private readonly List<(Slot Person, EventRole Role)> _participants = new();

        public Guid Id { get; } = id;
        public EventType Type { get; } = type;
        public City City { get; } = city;
        public Place Place { get; } = place;
        public DateTime OccurredAt { get; } = occurredAt;
        public DateTime CreatedAt { get; } = createdAt;
        public bool InSeries { get; set; }

        /// <summary>Set for chain events, whose texts come from the chain generator.</summary>
        public string? PresetTitle { get; init; }
        public string? PresetDescription { get; init; }
        public int? PresetSeverity { get; init; }
        public IReadOnlyList<(Slot Person, EventRole Role)> Participants => _participants;

        /// <summary>Adds the person unless they already take part; one role per person and event.</summary>
        public bool Add(Slot person, EventRole role)
        {
            if (_participants.Exists(p => p.Person == person))
            {
                return false;
            }

            _participants.Add((person, role));
            return true;
        }
    }

    private sealed record Place(double Latitude, double Longitude, string Street, string Address);
}
