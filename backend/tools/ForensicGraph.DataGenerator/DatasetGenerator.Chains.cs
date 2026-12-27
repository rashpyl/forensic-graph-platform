using System.Globalization;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.DataGenerator;

/// <summary>
/// Event chains for event-link prediction: events that belong together although they share
/// no person, and decoys that only look as if they did (see <see cref="ChainScenario"/> and
/// <see cref="DecoyKind"/>). Everything here draws from its own random generator, seeded
/// from the dataset seed, so adding chains leaves the rest of the dataset as it was.
/// </summary>
public static partial class DatasetGenerator
{
    /// <summary>Chains and decoys per 10 000 events; at least one of each.</summary>
    private static class ChainCounts
    {
        public const int GetawayCar = 30;
        public const int Courier = 25;
        public const int Stalkers = 12;
        public const int StolenGoods = 30;
        public const int Skimming = 15;
        public const int TrafficOffenses = 300;
        public const int VehicleThefts = 120;
        public const int TheftsFromCars = 50;
        public const int NearbyBurglaryAndSpeeding = 30;
        public const int ShopBurglaries = 40;
        public const int PhoneThefts = 80;
        public const int WifiComplaints = 25;
        public const int OrdinaryComplaints = 60;
        public const int SimilarBurglaries = 40;
        public const int SimilarListings = 40;
        public const int AtmMentions = 50;
        public const int CouriersWithoutFollowUp = 40;
    }

    private sealed partial class Builder
    {
        private readonly Random _chain = new(seed ^ 0x0C4A1A5);
        private readonly List<Draft> _chainDrafts = new();
        private readonly List<ChainPlan> _chains = new();
        private readonly List<DecoyTruth> _decoys = new();

        private void PlanChains(EventChainOptions options)
        {
            var scale = eventCount / 10_000.0;
            int Count(int perTenThousand) => Math.Max(1, (int)Math.Round(perTenThousand * scale));

            Repeat(Count(ChainCounts.GetawayCar), AddGetawayCar);
            Repeat(Count(ChainCounts.Courier), AddCourier);
            Repeat(Count(ChainCounts.Stalkers), AddStalker);
            Repeat(Count(ChainCounts.StolenGoods), AddStolenGoods);
            Repeat(Count(ChainCounts.Skimming), AddSkimming);
            AddDecoys(Count);

            // One draw per link, after everything else: a lower share records a subset of the
            // links recorded at a higher one, and the events are the same for every share.
            foreach (var link in _chains.SelectMany(c => c.Links))
            {
                var draw = _chain.NextDouble();
                link.Recorded = link.Fixed ?? draw < options.LinkRecordedShare;
            }
        }

        private static void Repeat(int times, Action action)
        {
            for (var i = 0; i < times; i++)
            {
                action();
            }
        }

        // ── S1: stolen car, burglary, speeding ────────────────────────────────────

        private void AddGetawayCar()
        {
            var chain = NewChain(ChainScenario.GetawayCar);
            var city = _chain.Pick(Catalog.Cities);
            var car = NewCar(detailChance: 0.6, plateChance: 0.5);

            // At most 180 days between the theft and the burglary, so start late enough.
            var burglaryAt = Local(city, Day(_chain.Next(185, PeriodDays - 2)), NightHour());
            var shop = ShopBurglary(city, burglaryAt, witnessColour: _chain.Chance(0.4) ? car.Colour : null);

            var lagDays = TheftLeadDays();
            var theftCity = NearbyCity(city, sameCity: 0.7, sameCountry: 0.2);
            var theftAt = AtRandomHour(theftCity, Day(DayOf(burglaryAt) - lagDays), _chain);
            if (theftAt >= burglaryAt)
            {
                theftAt = burglaryAt.AddHours(-_chain.Next(2, 12));
            }

            var theft = VehicleTheftEvent(theftCity, theftAt, car, withDetail: car.Detail is not null);
            var speeding = SpeedingEvent(
                city, At(shop.Place, _chain.Next(300, 3001), city), burglaryAt.AddMinutes(_chain.Next(1, 16)), car,
                withPlate: car.Plate is not null && _chain.Chance(0.7));

            chain.Add(theft, shop, speeding);
            chain.Link(shop, speeding, "Close in time and place.");
            chain.Link(theft, speeding, "Same vehicle.");
            chain.Note = $"{car.Describe(detail: true)}{car.PlateNote}; stolen {(burglaryAt - theftAt).TotalDays:F0} days before the burglary.";
        }

        /// <summary>Usually within two weeks, sometimes months: the offenders may lie low first.</summary>
        private int TheftLeadDays()
        {
            var roll = _chain.NextDouble();
            return roll < 0.6 ? _chain.Next(0, 15) : roll < 0.9 ? _chain.Next(15, 61) : _chain.Next(61, 181);
        }

        // ── S2: phone scam with a courier, the car seen abroad ────────────────────

        private void AddCourier()
        {
            var chain = NewChain(ChainScenario.Courier);
            var city = _chain.Pick(Catalog.Cities);
            var car = NewCar(detailChance: 0.4, plateChance: 0.4);
            var count = _chain.NextDouble() switch { < 0.7 => 1, < 0.9 => 2, _ => 3 };

            var day = _chain.Next(2, PeriodDays - 76);
            Draft? previous = null;
            for (var k = 0; k < count; k++)
            {
                if (k > 0)
                {
                    day += _chain.Next(1, 15);
                }

                var fraud = CourierFraud(city, Local(city, Day(day), _chain.Next(10, 18) + _chain.NextDouble()), car,
                    withDetail: car.Detail is not null && _chain.Chance(0.5));
                chain.Add(fraud);
                if (previous is not null)
                {
                    chain.Link(previous, fraud, "Same courier vehicle.");
                }

                previous = fraud;
            }

            var abroad = NearbyCity(city, sameCity: 0, sameCountry: 0.1);
            var parkedAt = AtRandomHour(abroad, Day(day + _chain.Next(1, 31)), _chain);
            var parking = ParkingEvent(abroad, RandomPlace(abroad, _chain), parkedAt, car,
                withDetail: car.Detail is not null && _chain.Chance(0.3),
                withPlate: car.Plate is not null && _chain.Chance(0.5));
            chain.Add(parking);
            chain.Link(previous!, parking, "Same vehicle.");
            chain.Note = $"Courier car: {car.Describe(detail: true)}{car.PlateNote}; ticketed in {abroad.Name}.";
        }

        // ── S3: one stalker, several victims, public Wi-Fi ────────────────────────

        private void AddStalker()
        {
            var chain = NewChain(ChainScenario.Stalking);
            var city = _chain.Pick(Catalog.Cities);
            var phone = _chain.Pick(ChainCatalog.Phones);
            var venues = ChainCatalog.Venues.OrderBy(_ => _chain.Next()).Take(_chain.Next(3, 6)).ToList()
                .Select(name => (Name: name, Place: RandomPlace(city, _chain, radiusShare: 0.25)))
                .Select(v => (Label: $"{v.Name} on {v.Place.Street}", v.Place))
                .ToList();
            var venuePicker = new WeightedPicker<(string Label, Place Place)>(venues.Select(v => (v, 0.5 + _chain.NextDouble())));

            // The stalker's hours: one window in the morning, one in the evening.
            var morning = 7 + (2 * _chain.NextDouble());
            var evening = 18 + (3 * _chain.NextDouble());
            var morningLength = 0.5 + _chain.NextDouble();
            var eveningLength = 0.5 + _chain.NextDouble();

            var victims = _chain.Next(2, 4);
            var start = _chain.Next(2, PeriodDays - 130);
            Draft? previousComplaint = null;
            for (var v = 0; v < victims; v++)
            {
                var victim = NewCivilian(city);
                var complaintAt = Local(city, Day(start), 9 + (8 * _chain.NextDouble()));
                var complaint = ChainDraft(
                    EventType.Harassment, city, RandomPlace(city, _chain), complaintAt,
                    _chain.Pick(ChainCatalog.HarassmentTitles), StalkingComplaintText(city));
                complaint.Add(victim, EventRole.Victim);
                chain.Add(complaint);
                if (previousComplaint is not null)
                {
                    // The victims do not know each other: two separate cases.
                    chain.Link(previousComplaint, complaint, "Same offender.", recorded: false);
                }

                var previous = complaint;
                var days = Enumerable.Range(start + 1, 42).OrderBy(_ => _chain.Next()).Take(_chain.Next(4, 9)).Order();
                foreach (var day in days)
                {
                    var both = _chain.Chance(0.25);
                    var useMorning = both || _chain.Chance(0.6);
                    var windows = new List<(double Start, double Length)>();
                    if (useMorning)
                    {
                        windows.Add((morning, morningLength));
                    }

                    if (both || !useMorning)
                    {
                        windows.Add((evening, eveningLength));
                    }

                    foreach (var (from, length) in windows)
                    {
                        var begin = from + ((_chain.NextDouble() - 0.5) * 0.5);
                        var venue = venuePicker.Next(_chain);
                        var startedAt = Local(city, Day(day), begin);
                        var episode = ChainDraft(
                            EventType.Harassment, city, Near(venue.Place, 15, venue.Place.Address, _chain), startedAt,
                            "Harassing messages traced to public Wi-Fi",
                            WifiEpisodeText(city, startedAt, startedAt.AddHours(length), phone, venue.Label),
                            entryDelay: TimeSpan.FromHours(_chain.Next(24, 24 * 7)));
                        episode.Add(victim, EventRole.Victim);
                        chain.Add(episode);
                        chain.Link(previous, episode, "Same case.", recorded: true);
                        previous = episode;
                    }
                }

                previousComplaint = complaint;
                start += _chain.Next(0, 41);
            }

            chain.Note = string.Create(CultureInfo.InvariantCulture,
                $"{phone} via public Wi-Fi; active about {Clock(morning)}–{Clock(morning + morningLength)} and "
                + $"{Clock(evening)}–{Clock(evening + eveningLength)} local time; venues: {string.Join("; ", venues.Select(v => v.Label))}.");
        }

        // ── S4: distinctive item stolen and offered for sale ──────────────────────

        private void AddStolenGoods()
        {
            var chain = NewChain(ChainScenario.StolenGoods);
            var city = _chain.Pick(Catalog.Cities);
            var (item, engraving) = _chain.Pick(ChainCatalog.DistinctiveItems);
            var mark = engraving ? $"engraved '{Initials()} {_chain.Next(1985, 2024)}'" : $"serial number ending {Code(4)}";
            var marked = $"{item} ({mark})";

            var burglaryAt = AtRandomHour(city, Day(_chain.Next(2, PeriodDays - 25)), _chain);
            var burglary = ApartmentBurglary(city, burglaryAt, marked);
            var saleCity = NearbyCity(city, sameCity: 0.7, sameCountry: 0.2);
            var saleAt = AtRandomHour(saleCity, Day(DayOf(burglaryAt) + _chain.Next(2, 21)), _chain);
            var sale = GoodsForSale(saleCity, saleAt, _chain.Chance(0.9) ? marked : item);

            chain.Add(burglary, sale);
            chain.Link(burglary, sale, "Same item.");
            chain.Note = $"Stolen {marked}; offered for sale in {saleCity.Name}.";
        }

        // ── S5: skimmed ATM, card fraud against several victims ───────────────────

        private void AddSkimming()
        {
            var chain = NewChain(ChainScenario.Skimming);
            var city = _chain.Pick(Catalog.Cities);
            var (atm, atmPlace) = NewAtm(city);
            var windowStart = _chain.Next(2, PeriodDays - 25);
            var windowLength = _chain.Next(2, 11);

            var events = new List<Draft>();
            for (var k = _chain.Next(3, 9); k > 0; k--)
            {
                var usedAt = Local(city, Day(windowStart + _chain.Next(windowLength)), 8 + (13 * _chain.NextDouble()));
                var fraudAt = AtRandomHour(city, Day(DayOf(usedAt) + _chain.Next(1, 6)), _chain);
                events.Add(SkimmingFraud(city, fraudAt, atm, usedAt));
            }

            if (_chain.Chance(0.4))
            {
                var foundAt = Local(city, Day(windowStart + windowLength), 8 + (10 * _chain.NextDouble()));
                var device = ChainDraft(
                    EventType.Fraud, city, Near(atmPlace, 10, atmPlace.Address, _chain), foundAt, "Card skimming at an ATM",
                    $"A skimming device and a hidden camera were found on the {atm}, {city.Name}, at {LocalClock(city, foundAt)}.");
                device.Add(NewCivilian(city), EventRole.Reporter);
                events.Add(device);
            }

            events.Sort((x, y) => x.OccurredAt.CompareTo(y.OccurredAt));
            chain.Add(events.ToArray());
            for (var i = 1; i < events.Count; i++)
            {
                chain.Link(events[i - 1], events[i], "Same ATM.");
            }

            chain.Note = $"Skimmed {atm}, {city.Name}.";
        }

        // ── Decoys and background events of the new types ─────────────────────────

        private void AddDecoys(Func<int, int> count)
        {
            var vehicles = new List<Guid>();
            Repeat(count(ChainCounts.TrafficOffenses), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var at = AtRandomHour(city, Day(_chain.Next(1, PeriodDays - 1)), _chain);
                var car = NewCar(detailChance: 0.15, plateChance: 0.25);
                var roll = _chain.NextDouble();
                var offense = roll < 0.6
                    ? SpeedingEvent(city, RandomPlace(city, _chain), at, car, withPlate: car.Plate is not null)
                    : roll < 0.9
                        ? ParkingEvent(city, RandomPlace(city, _chain), at, car, car.Detail is not null, car.Plate is not null)
                        : RedLightEvent(city, at, car);
                if (_chain.Chance(0.3))
                {
                    offense.Add(NewCivilian(city), EventRole.Suspect);
                }

                vehicles.Add(offense.Id);
            });
            Repeat(count(ChainCounts.VehicleThefts), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var car = NewCar(detailChance: 0.3, plateChance: 0.3);
                var at = AtRandomHour(city, Day(_chain.Next(1, PeriodDays - 1)), _chain);
                vehicles.Add(VehicleTheftEvent(city, at, car, withDetail: car.Detail is not null).Id);
            });
            Repeat(count(ChainCounts.TheftsFromCars), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var place = RandomPlace(city, _chain);
                var car = NewCar(detailChance: 0.15, plateChance: 0);
                var at = AtRandomHour(city, Day(_chain.Next(1, PeriodDays - 1)), _chain);
                var theft = ChainDraft(EventType.Theft, city, place, at, "Theft from a parked car",
                    $"Items were stolen from a {car.Describe(car.Detail is not null)} parked on {place.Street}, {city.Name}; "
                    + $"reported at {LocalClock(city, at)}.");
                theft.Add(NewCivilian(city), EventRole.Victim);
                vehicles.Add(theft.Id);
            });
            _decoys.Add(new DecoyTruth(DecoyKind.CommonVehicle, vehicles));

            Repeat(count(ChainCounts.NearbyBurglaryAndSpeeding), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var burglaryAt = Local(city, Day(_chain.Next(2, PeriodDays - 2)), NightHour());
                var shop = ShopBurglary(city, burglaryAt,
                    witnessColour: _chain.Chance(0.4) ? ChainCatalog.Colours.Next(_chain) : null);
                var car = NewCar(detailChance: 0, plateChance: 0.4);
                var speeding = SpeedingEvent(city, At(shop.Place, _chain.Next(300, 3001), city),
                    burglaryAt.AddMinutes(_chain.Next(1, 31)), car, withPlate: car.Plate is not null);
                _decoys.Add(new DecoyTruth(DecoyKind.NearbyBurglaryAndSpeeding, [shop.Id, speeding.Id]));
            });
            Repeat(count(ChainCounts.ShopBurglaries), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                ShopBurglary(city, Local(city, Day(_chain.Next(2, PeriodDays - 2)), NightHour()),
                    witnessColour: _chain.Chance(0.3) ? ChainCatalog.Colours.Next(_chain) : null);
            });

            var wifi = new List<Guid>();
            Repeat(count(ChainCounts.PhoneThefts), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var place = RandomPlace(city, _chain, radiusShare: 0.25);
                var at = AtRandomHour(city, Day(_chain.Next(1, PeriodDays - 1)), _chain);
                var theft = ChainDraft(EventType.Theft, city, place, at, "Phone stolen in a café",
                    $"An {_chain.Pick(ChainCatalog.Phones)} was taken from a table at {_chain.Pick(ChainCatalog.Venues)} "
                    + $"on {place.Street}, {city.Name}, at about {LocalClock(city, at)}.");
                theft.Add(NewCivilian(city), EventRole.Victim);
                wifi.Add(theft.Id);
            });
            Repeat(count(ChainCounts.WifiComplaints), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var at = Local(city, Day(_chain.Next(1, PeriodDays - 1)), 9 + (8 * _chain.NextDouble()));
                var place = RandomPlace(city, _chain);
                var complaint = ChainDraft(EventType.Harassment, city, place, at, _chain.Pick(ChainCatalog.HarassmentTitles),
                    $"{StalkingComplaintText(city)} Some of the messages came from an {_chain.Pick(ChainCatalog.Phones)} "
                    + $"using the public Wi-Fi of {_chain.Pick(ChainCatalog.Venues)} on {_chain.Pick(city.Streets)}.");
                complaint.Add(NewCivilian(city), EventRole.Victim);
                wifi.Add(complaint.Id);
            });
            _decoys.Add(new DecoyTruth(DecoyKind.PublicWifiOrPhone, wifi));
            Repeat(count(ChainCounts.OrdinaryComplaints), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var at = AtRandomHour(city, Day(_chain.Next(1, PeriodDays - 1)), _chain);
                var complaint = ChainDraft(EventType.Harassment, city, RandomPlace(city, _chain), at,
                    _chain.Pick(ChainCatalog.HarassmentTitles), _chain.Pick(ChainCatalog.OrdinaryHarassment));
                complaint.Add(NewCivilian(city), EventRole.Victim);
            });

            var items = new List<Guid>();
            Repeat(count(ChainCounts.SimilarBurglaries), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var at = AtRandomHour(city, Day(_chain.Next(1, PeriodDays - 1)), _chain);
                items.Add(ApartmentBurglary(city, at, _chain.Pick(ChainCatalog.DistinctiveItems).Item).Id);
            });
            Repeat(count(ChainCounts.SimilarListings), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var at = AtRandomHour(city, Day(_chain.Next(1, PeriodDays - 1)), _chain);
                items.Add(GoodsForSale(city, at, _chain.Pick(ChainCatalog.DistinctiveItems).Item).Id);
            });
            _decoys.Add(new DecoyTruth(DecoyKind.SimilarItem, items));

            var atms = new List<Guid>();
            Repeat(count(ChainCounts.AtmMentions), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var (atm, _) = NewAtm(city);
                var usedAt = Local(city, Day(_chain.Next(1, PeriodDays - 8)), 8 + (13 * _chain.NextDouble()));
                atms.Add(SkimmingFraud(city, AtRandomHour(city, Day(DayOf(usedAt) + _chain.Next(1, 6)), _chain), atm, usedAt).Id);
            });
            _decoys.Add(new DecoyTruth(DecoyKind.AtmMention, atms));

            var couriers = new List<Guid>();
            Repeat(count(ChainCounts.CouriersWithoutFollowUp), () =>
            {
                var city = _chain.Pick(Catalog.Cities);
                var car = NewCar(detailChance: 0.2, plateChance: 0);
                var at = Local(city, Day(_chain.Next(1, PeriodDays - 1)), _chain.Next(10, 18) + _chain.NextDouble());
                couriers.Add(CourierFraud(city, at, car, withDetail: car.Detail is not null).Id);
            });
            _decoys.Add(new DecoyTruth(DecoyKind.CourierWithoutFollowUp, couriers));
        }

        // ── Events shared by chains and decoys (same wording for both) ────────────

        private Draft ShopBurglary(City city, DateTime at, string? witnessColour)
        {
            var place = RandomPlace(city, _chain);
            var shop = _chain.Pick(ChainCatalog.Shops);
            var witness = witnessColour is null ? "" : $" A witness saw a {witnessColour} car leaving at speed.";
            var draft = ChainDraft(EventType.Burglary, city, place, at, "Break-in at a shop",
                $"Break-in at {Article(shop)} {shop} on {place.Street}, {city.Name}, at about {LocalClock(city, at)}. "
                + $"The shop window was smashed and goods were taken.{witness}");
            draft.Add(NewCivilian(city), EventRole.Victim);
            return draft;
        }

        private Draft ApartmentBurglary(City city, DateTime at, string item)
        {
            var place = RandomPlace(city, _chain);
            var common = ChainCatalog.CommonItems.OrderBy(_ => _chain.Next()).Take(_chain.Next(1, 3));
            var stolen = string.Join(", ", common.Append($"a {item}").OrderBy(_ => _chain.Next()));
            var draft = ChainDraft(EventType.Burglary, city, place, at, "Apartment burglary",
                $"Burglary of an apartment on {place.Street}, {city.Name}, discovered at about {LocalClock(city, at)}. "
                + $"Stolen: {stolen}.");
            draft.Add(NewCivilian(city), EventRole.Victim);
            return draft;
        }

        private Draft GoodsForSale(City city, DateTime at, string item)
        {
            var place = RandomPlace(city, _chain);
            var text = _chain.Next(3) switch
            {
                0 => $"An online listing offered a {item} for well below its market price; the seller arranged to meet "
                    + $"buyers on {place.Street}, {city.Name}.",
                1 => $"A pawn shop on {place.Street}, {city.Name}, reported a man trying to sell a {item} without a receipt.",
                _ => $"A buyer reported that the {item} he bought on {place.Street}, {city.Name}, may be stolen.",
            };
            var draft = ChainDraft(EventType.Other, city, place, at, "Suspected stolen goods offered for sale", text);
            if (_chain.Chance(0.6))
            {
                draft.Add(NewCivilian(city), EventRole.Reporter);
            }

            return draft;
        }

        private Draft CourierFraud(City city, DateTime at, Car car, bool withDetail)
        {
            var place = RandomPlace(city, _chain);
            var (_, currency, min, max) = ChainCatalog.Banking[city.Country];
            var draft = ChainDraft(EventType.Fraud, city, place, at, "Phone scam targeting a pensioner",
                $"A pensioner from {place.Street}, {city.Name}, received calls from a man {_chain.Pick(ChainCatalog.ScamPretexts)}. "
                + $"She handed {_chain.Next(min, max) / 100 * 100} {currency} in cash to a courier who arrived at {LocalClock(city, at)} "
                + $"in a {car.Describe(withDetail)}.");
            draft.Add(NewCivilian(city), EventRole.Victim);
            if (_chain.Chance(0.5))
            {
                draft.Add(NewCivilian(city), EventRole.Reporter);
            }

            return draft;
        }

        private Draft SkimmingFraud(City city, DateTime at, string atm, DateTime usedAt)
        {
            var (_, currency, min, max) = ChainCatalog.Banking[city.Country];
            var draft = ChainDraft(EventType.Fraud, city, RandomPlace(city, _chain), at, "Unauthorised card payments",
                $"Unauthorised card payments of {_chain.Next(min, max) / 10 * 10} {currency} were made abroad. "
                + $"The victim last withdrew cash at the {atm}, {city.Name}, on {LocalDate(city, usedAt)}.");
            draft.Add(NewCivilian(city), EventRole.Victim);
            return draft;
        }

        private Draft VehicleTheftEvent(City city, DateTime at, Car car, bool withDetail)
        {
            var place = RandomPlace(city, _chain);
            var draft = ChainDraft(EventType.VehicleTheft, city, place, at, _chain.Pick(ChainCatalog.VehicleTheftTitles),
                $"Owner reported a {car.Describe(withDetail)}{car.PlateNote} stolen from {place.Street}, {city.Name}; "
                + $"last seen at about {LocalClock(city, at)}.");
            draft.Add(NewCivilian(city), EventRole.Victim);
            return draft;
        }

        private Draft SpeedingEvent(City city, Place place, DateTime at, Car car, bool withPlate)
        {
            var limit = _chain.Pick(ChainCatalog.SpeedLimits);
            return ChainDraft(EventType.TrafficOffense, city, place, at, "Speeding recorded by a traffic camera",
                $"A traffic camera on {place.Street}, {city.Name}, recorded a {car.Describe(detail: false)} at "
                + $"{limit + _chain.Next(20, 71)} km/h in a {limit} km/h zone at {LocalClock(city, at)}."
                + (withPlate ? $" Plate partly readable: '{car.Plate}…'." : " Plate not readable."),
                entryDelay: TimeSpan.FromHours(_chain.Next(1, 73)));
        }

        private Draft ParkingEvent(City city, Place place, DateTime at, Car car, bool withDetail, bool withPlate)
        {
            return ChainDraft(EventType.TrafficOffense, city, place, at, "Illegal parking",
                $"A {car.Describe(withDetail)} was ticketed for parking on a pavement on {place.Street}, {city.Name}, "
                + $"at {LocalClock(city, at)}." + (withPlate ? $" Plate begins '{car.Plate}'." : ""),
                entryDelay: TimeSpan.FromHours(_chain.Next(1, 49)));
        }

        private Draft RedLightEvent(City city, DateTime at, Car car)
        {
            var place = RandomPlace(city, _chain);
            return ChainDraft(EventType.TrafficOffense, city, place, at, "Red light violation",
                $"A {car.Describe(detail: false)} drove through a red light at a crossing on {place.Street}, {city.Name}, "
                + $"at {LocalClock(city, at)}.",
                entryDelay: TimeSpan.FromHours(_chain.Next(1, 73)));
        }

        private string StalkingComplaintText(City city) => _chain.Next(3) switch
        {
            0 => $"A woman from {city.Name} reported weeks of threatening messages; her home address and photos were "
                + "published online (doxing). She does not know who is behind it.",
            1 => $"A young woman in {city.Name} reported anonymous messages describing where she had been that day, and "
                + "that her address appeared on a forum. She has no idea who sends them.",
            _ => $"A woman reported that an unknown person writes to her every day from new accounts and posted her "
                + $"phone number and workplace in {city.Name} online.",
        };

        private static string WifiEpisodeText(City city, DateTime from, DateTime to, string phone, string venue) =>
            $"Police check of the messages received by the victim: sent between {LocalClock(city, from)} and "
            + $"{LocalClock(city, to)} from an {phone} connected to the public Wi-Fi of {venue}, {city.Name}.";

        // ── Building blocks ───────────────────────────────────────────────────────

        private ChainPlan NewChain(ChainScenario scenario)
        {
            var chain = new ChainPlan(_chains.Count + 1, scenario);
            _chains.Add(chain);
            return chain;
        }

        /// <summary>
        /// A chain event: its texts are fixed here, so <see cref="Materialize"/> takes nothing
        /// from the main generator for it. Entered 10 minutes to 48 hours after it happened,
        /// unless <paramref name="entryDelay"/> says otherwise.
        /// </summary>
        private Draft ChainDraft(
            EventType type, City city, Place place, DateTime occurredAt, string title, string description,
            TimeSpan? entryDelay = null)
        {
            if (occurredAt < PeriodStart || occurredAt >= PeriodEnd)
            {
                throw new InvalidOperationException($"A chain event at {occurredAt:O} is outside the period.");
            }

            var delay = entryDelay ?? TimeSpan.FromMinutes(_chain.Next(10, 48 * 60));
            var (min, max) = Catalog.Severity[type];
            var draft = new Draft(NewId(_chain), type, city, place, occurredAt, Capped(occurredAt + delay))
            {
                PresetTitle = title,
                PresetDescription = description,
                PresetSeverity = _chain.Next(min, max + 1),
            };
            _chainDrafts.Add(draft);
            return draft;
        }

        private Slot NewCivilian(City city) => new(NewId(_chain), city, SlotKind.Civilian);

        private Car NewCar(double detailChance, double plateChance)
        {
            var (model, body) = ChainCatalog.Cars.Next(_chain);
            var colour = ChainCatalog.Colours.Next(_chain);
            var detail = _chain.Chance(detailChance) ? _chain.Pick(ChainCatalog.CarDetails) : null;
            var plate = _chain.Chance(plateChance) ? Code(3) : null;
            return new Car(colour, model, body, detail, plate);
        }

        private (string Label, Place Place) NewAtm(City city)
        {
            var place = RandomPlace(city, _chain);
            var bank = _chain.Pick(ChainCatalog.Banking[city.Country].Banks);
            return ($"{bank} ATM on {place.Street} {_chain.Next(1, 120)}", place);
        }

        /// <summary>
        /// A city for the other end of a chain: the same one, another one in the same country,
        /// or one in another country, with the given chances (the rest goes abroad).
        /// </summary>
        private City NearbyCity(City city, double sameCity, double sameCountry)
        {
            var roll = _chain.NextDouble();
            var domestic = Catalog.Cities.Where(c => c.Country == city.Country && c != city).ToList();
            if (roll < sameCity)
            {
                return city;
            }

            if (roll < sameCity + sameCountry && domestic.Count > 0)
            {
                return _chain.Pick(domestic);
            }

            return _chain.Pick(Catalog.Cities.Where(c => c.Country != city.Country).ToList());
        }

        /// <summary>A point <paramref name="meters"/> away in a random direction, on another street of the city.</summary>
        private Place At(Place from, double meters, City city)
        {
            var angle = _chain.NextDouble() * 2 * Math.PI;
            var latitude = from.Latitude + (meters * Math.Sin(angle) / MetersPerDegree);
            var longitude = from.Longitude + (meters * Math.Cos(angle) / (MetersPerDegree * Math.Cos(from.Latitude * Math.PI / 180)));
            var street = _chain.Pick(city.Streets);
            return new Place(Math.Round(latitude, 6), Math.Round(longitude, 6), street, $"{street} {_chain.Next(1, 120)}, {city.Name}");
        }

        /// <summary>23:30 to 04:00 local time, as hours from the start of the day (past 24 is the next day).</summary>
        private double NightHour() => 23.5 + (4.5 * _chain.NextDouble());

        private string Code(int length)
        {
            const string symbols = "ABCDEFGHJKLMNPRSTUVXYZ0123456789";
            return string.Create(length, _chain, (span, rng) =>
            {
                for (var i = 0; i < span.Length; i++)
                {
                    span[i] = symbols[rng.Next(symbols.Length)];
                }
            });
        }

        private static string Article(string word) => "aeiou".Contains(char.ToLowerInvariant(word[0])) ? "an" : "a";

        private string Initials() => $"{(char)('A' + _chain.Next(26))}.{(char)('A' + _chain.Next(26))}.";

        private List<EventLink> CreateChainLinks(IReadOnlyList<EventLink> existing)
        {
            var taken = existing.Select(l => PersonAssociation.OrderPair(l.FromEventId, l.ToEventId)).ToHashSet();
            var links = new List<EventLink>();
            foreach (var link in _chains.SelectMany(c => c.Links).Where(l => l.Recorded))
            {
                if (taken.Add(PersonAssociation.OrderPair(link.From.Id, link.To.Id)))
                {
                    var createdAt = Max(link.From.CreatedAt, link.To.CreatedAt).AddHours(_chain.Next(1, 73));
                    links.Add(EventLink.Create(link.From.Id, link.To.Id, link.Note, Capped(createdAt)));
                }
            }

            return links;
        }

        /// <summary>The local calendar day <paramref name="day"/> days after the start of the period.</summary>
        private static DateTime Day(int day) => PeriodStart.AddDays(day);

        private static int DayOf(DateTime utc) => (int)(utc - PeriodStart).TotalDays;

        /// <summary>A local time <paramref name="hours"/> after midnight of a local day, in UTC.</summary>
        private static DateTime Local(City city, DateTime localDay, double hours)
        {
            var local = DateTime.SpecifyKind(localDay.Date, DateTimeKind.Unspecified).AddMinutes(Math.Round(hours * 60));
            if (city.TimeZone.IsInvalidTime(local))
            {
                local = local.AddHours(1);
            }

            return TimeZoneInfo.ConvertTimeToUtc(local, city.TimeZone);
        }

        private static string LocalClock(City city, DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(utc, city.TimeZone).ToString("HH:mm", CultureInfo.InvariantCulture);

        private static string LocalDate(City city, DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(utc, city.TimeZone).ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

        private static string Clock(double hours)
        {
            var minutes = (int)Math.Round(hours * 60);
            return $"{minutes / 60 % 24:D2}:{minutes % 60:D2}";
        }
    }

    private sealed record Car(string Colour, string Model, string Body, string? Detail, string? Plate)
    {
        public string Describe(bool detail) =>
            detail && Detail is not null ? $"{Colour} {Model} {Body} with {Detail}" : $"{Colour} {Model} {Body}";

        public string PlateNote => Plate is null ? "" : $" (plate beginning '{Plate}')";
    }

    private sealed class ChainPlan(int id, ChainScenario scenario)
    {
        public int Id { get; } = id;
        public ChainScenario Scenario { get; } = scenario;
        public string Note { get; set; } = string.Empty;
        public List<Draft> Events { get; } = new();
        public List<PlannedLink> Links { get; } = new();

        public void Add(params Draft[] drafts) => Events.AddRange(drafts);

        /// <param name="recorded">Fixed for stalking; otherwise decided by the recorded share.</param>
        public void Link(Draft a, Draft b, string note, bool? recorded = null)
        {
            var (from, to) = a.OccurredAt <= b.OccurredAt ? (a, b) : (b, a);
            Links.Add(new PlannedLink(from, to, note, recorded));
        }

        public EventChainTruth ToTruth() => new(
            Id,
            Scenario,
            Note,
            Events.OrderBy(e => e.OccurredAt).ThenBy(e => e.Id).Select(e => e.Id).ToList(),
            Links.Select(l => new ChainLink(l.From.Id, l.To.Id, l.Recorded)).ToList());
    }

    private sealed class PlannedLink(Draft from, Draft to, string note, bool? fixedRecorded)
    {
        public Draft From { get; } = from;
        public Draft To { get; } = to;
        public string Note { get; } = note;
        public bool? Fixed { get; } = fixedRecorded;
        public bool Recorded { get; set; }
    }
}
