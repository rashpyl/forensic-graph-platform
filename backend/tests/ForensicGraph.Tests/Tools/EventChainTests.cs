using ForensicGraph.DataGenerator;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Locations;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Tools;

/// <summary>
/// Event chains for event-link prediction (<see cref="ChainScenario"/>): they leave the
/// rest of the dataset unchanged, share no person between the linked events, follow the
/// timing of each scenario, record about half of their links, and come with decoys.
/// </summary>
public sealed class EventChainTests
{
    private const int EventCount = 5000;
    private const int Seed = 11;

    private static readonly SyntheticDataset Base = DatasetGenerator.Generate(EventCount, Seed);
    private static readonly SyntheticDataset Chains = DatasetGenerator.Generate(EventCount, Seed, chains: new EventChainOptions());
    private static readonly Dictionary<Guid, CrimeEvent> Events = Chains.Events.ToDictionary(e => e.Id);
    private static readonly IReadOnlyList<EventChainTruth> Truth = Chains.Truth.EventChains!;

    [Fact]
    public void Without_chains_the_truth_has_no_chain_fields()
    {
        var json = Base.Truth.ToJson();

        Assert.DoesNotContain("eventChains", json);
        Assert.DoesNotContain("decoys", json);
        Assert.DoesNotContain("eventLinkRecordedShare", json);
    }

    [Fact]
    public void Chains_leave_the_base_dataset_unchanged()
    {
        var chained = Chains.Events.ToDictionary(e => e.Id);
        Assert.All(Base.Events, e =>
        {
            var c = chained[e.Id];
            Assert.Equal(
                (e.Title, e.EventType, e.Description, e.Address, e.OccurredAt, e.Severity, e.Latitude, e.Longitude, e.LocationId, e.CreatedAt),
                (c.Title, c.EventType, c.Description, c.Address, c.OccurredAt, c.Severity, c.Latitude, c.Longitude, c.LocationId, c.CreatedAt));
        });

        var persons = Chains.Persons.ToDictionary(p => p.Id);
        Assert.All(Base.Persons, p => Assert.Equal((p.FirstName, p.LastName, p.CreatedAt), (persons[p.Id].FirstName, persons[p.Id].LastName, persons[p.Id].CreatedAt)));
        Assert.Superset(
            Base.Participants.Select(p => (p.CrimeEventId, p.PersonId, p.Role)).ToHashSet(),
            Chains.Participants.Select(p => (p.CrimeEventId, p.PersonId, p.Role)).ToHashSet());
        Assert.Equal(
            Base.Associations.Select(a => (a.PersonAId, a.PersonBId, a.Type, a.Confidence, a.Note, a.CreatedAt)),
            Chains.Associations.Select(a => (a.PersonAId, a.PersonBId, a.Type, a.Confidence, a.Note, a.CreatedAt)));
        Assert.Equal(Base.Truth.HiddenAssociations, Chains.Truth.HiddenAssociations);
        Assert.Superset(
            Base.Links.Select(l => (l.FromEventId, l.ToEventId, l.CreatedAt)).ToHashSet(),
            Chains.Links.Select(l => (l.FromEventId, l.ToEventId, l.CreatedAt)).ToHashSet());
        Assert.Equal(Base.Truth.Series.Select(s => s.Events), Chains.Truth.Series.Select(s => s.Events));
    }

    [Fact]
    public void Same_seed_gives_the_same_chains()
    {
        var again = DatasetGenerator.Generate(EventCount, Seed, chains: new EventChainOptions());

        Assert.Equal(Chains.Truth.ToJson(), again.Truth.ToJson());
        Assert.Equal(
            Chains.Events.Select(e => (e.Id, e.Description, e.OccurredAt, e.LocationId)),
            again.Events.Select(e => (e.Id, e.Description, e.OccurredAt, e.LocationId)));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    [InlineData(20_000)]
    public void Many_seeds_generate_chains_without_errors(int count)
    {
        for (var seed = 1; seed <= 15; seed++)
        {
            var dataset = DatasetGenerator.Generate(count, seed, chains: new EventChainOptions());
            Assert.Equal(Enum.GetValues<ChainScenario>().Length, dataset.Truth.EventChains!.Select(c => c.Scenario).Distinct().Count());
        }
    }

    [Fact]
    public void Every_scenario_is_present_and_new_types_appear_only_in_chains_and_decoys()
    {
        Assert.Equal(Enum.GetValues<ChainScenario>().Order(), Truth.Select(c => c.Scenario).Distinct().Order());

        var baseIds = Base.Events.Select(e => e.Id).ToHashSet();
        var added = Chains.Events.Where(e => !baseIds.Contains(e.Id)).Select(e => e.Id).ToHashSet();
        var chainEvents = Truth.SelectMany(c => c.Events).ToHashSet();
        var decoyEvents = Chains.Truth.Decoys!.SelectMany(d => d.Events).ToHashSet();
        Assert.Empty(chainEvents.Intersect(decoyEvents));
        Assert.Subset(added, chainEvents);
        Assert.Subset(added, decoyEvents);
        Assert.DoesNotContain(Base.Events, e => e.EventType is EventType.TrafficOffense or EventType.VehicleTheft or EventType.Harassment);
    }

    [Fact]
    public void Linked_events_of_a_chain_share_no_person_except_episodes_of_one_victim()
    {
        var people = Chains.Participants.GroupBy(p => p.CrimeEventId).ToDictionary(g => g.Key, g => g.Select(p => p.PersonId).ToHashSet());
        HashSet<Guid> Of(Guid id) => people.TryGetValue(id, out var set) ? set : [];

        foreach (var chain in Truth)
        {
            foreach (var link in chain.Links)
            {
                var shared = Of(link.FromEventId).Intersect(Of(link.ToEventId)).Any();
                // Episodes of one stalking victim are one case (always recorded) and share the victim.
                Assert.Equal(chain.Scenario == ChainScenario.Stalking && link.Recorded, shared);
            }
        }
    }

    [Fact]
    public void Getaway_car_is_stolen_before_and_caught_speeding_minutes_after_the_burglary_nearby()
    {
        foreach (var chain in Truth.Where(c => c.Scenario == ChainScenario.GetawayCar))
        {
            var theft = Single(chain, EventType.VehicleTheft);
            var burglary = Single(chain, EventType.Burglary);
            var speeding = Single(chain, EventType.TrafficOffense);
            var car = CarOf(chain.Note);

            Assert.InRange(burglary.OccurredAt - theft.OccurredAt, TimeSpan.Zero, TimeSpan.FromDays(181));
            Assert.InRange(speeding.OccurredAt - burglary.OccurredAt, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(15));
            Assert.InRange(Meters(burglary, speeding), 250, 3100);
            Assert.Contains(car, theft.Description);
            Assert.Contains(car, speeding.Description);
        }

        // Some cars are used months after they were stolen.
        Assert.Contains(Truth.Where(c => c.Scenario == ChainScenario.GetawayCar), c =>
            Single(c, EventType.Burglary).OccurredAt - Single(c, EventType.VehicleTheft).OccurredAt > TimeSpan.FromDays(30));
    }

    [Fact]
    public void Courier_car_is_ticketed_in_another_city_after_the_scams()
    {
        foreach (var chain in Truth.Where(c => c.Scenario == ChainScenario.Courier))
        {
            var frauds = chain.Events.Select(id => Events[id]).Where(e => e.EventType == EventType.Fraud).ToList();
            var parking = Single(chain, EventType.TrafficOffense);
            var car = CarOf(chain.Note["Courier car: ".Length..]);

            Assert.InRange(frauds.Count, 1, 3);
            Assert.All(frauds, f => Assert.Contains(car, f.Description));
            Assert.Contains(car, parking.Description);
            Assert.InRange(parking.OccurredAt - frauds.Max(f => f.OccurredAt), TimeSpan.Zero, TimeSpan.FromDays(31));
            Assert.True(Meters(frauds[0], parking) > 50_000, "The car is ticketed in another city.");
        }
    }

    [Fact]
    public void Stalking_links_victims_only_through_hidden_links_and_episodes_follow_the_stalkers_places()
    {
        foreach (var chain in Truth.Where(c => c.Scenario == ChainScenario.Stalking))
        {
            var complaints = chain.Events.Select(id => Events[id]).Where(e => !e.Description!.Contains("Police check")).ToList();
            var episodes = chain.Events.Select(id => Events[id]).Where(e => e.Description!.Contains("Police check")).ToList();

            Assert.InRange(complaints.Count, 2, 3);
            Assert.Equal(complaints.Count - 1, chain.Links.Count(l => !l.Recorded));
            Assert.All(chain.Links.Where(l => !l.Recorded), l =>
            {
                Assert.Contains(l.FromEventId, complaints.Select(c => c.Id));
                Assert.Contains(l.ToEventId, complaints.Select(c => c.Id));
            });
            Assert.All(episodes, e => Assert.Equal(EventType.Harassment, e.EventType));
            Assert.All(episodes, e => Assert.Contains("public Wi-Fi", e.Description));

            // A few venues serve all victims: their episodes share locations.
            Assert.InRange(episodes.Select(e => e.LocationId).Distinct().Count(), 1, 5);
        }
    }

    [Fact]
    public void Stolen_item_is_offered_for_sale_days_later_and_atm_victims_name_the_same_atm()
    {
        foreach (var chain in Truth.Where(c => c.Scenario == ChainScenario.StolenGoods))
        {
            var burglary = Single(chain, EventType.Burglary);
            var sale = Single(chain, EventType.Other);
            Assert.InRange(sale.OccurredAt - burglary.OccurredAt, TimeSpan.FromDays(1), TimeSpan.FromDays(21));
        }

        foreach (var chain in Truth.Where(c => c.Scenario == ChainScenario.Skimming))
        {
            var atm = chain.Note["Skimmed ".Length..].Split(',')[0];
            var events = chain.Events.Select(id => Events[id]).ToList();
            Assert.True(events.Count(e => e.Description!.Contains("withdrew")) >= 3);
            Assert.All(events, e => Assert.Contains(atm, e.Description));
        }
    }

    [Fact]
    public void About_half_of_the_links_are_recorded_and_exactly_those_are_event_links()
    {
        var recorded = Chains.Links.Select(l => (l.FromEventId, l.ToEventId)).ToHashSet();
        var links = Truth.Where(c => c.Scenario != ChainScenario.Stalking).SelectMany(c => c.Links).ToList();

        Assert.All(Truth.SelectMany(c => c.Links), l => Assert.Equal(l.Recorded, recorded.Contains((l.FromEventId, l.ToEventId))));
        Assert.InRange(links.Count(l => l.Recorded) / (double)links.Count, 0.35, 0.65);
        Assert.All(Truth.SelectMany(c => c.Links), l => Assert.True(Events[l.FromEventId].OccurredAt <= Events[l.ToEventId].OccurredAt));
    }

    [Fact]
    public void A_lower_share_records_a_subset_of_the_links_and_changes_nothing_else()
    {
        var lower = DatasetGenerator.Generate(EventCount, Seed, chains: new EventChainOptions(0.1));

        Assert.Equal(
            Chains.Events.Select(e => (e.Id, e.Description, e.OccurredAt, e.LocationId)),
            lower.Events.Select(e => (e.Id, e.Description, e.OccurredAt, e.LocationId)));
        var before = Truth.SelectMany(c => c.Links).ToList();
        var after = lower.Truth.EventChains!.SelectMany(c => c.Links).ToList();
        Assert.Equal(before.Select(l => (l.FromEventId, l.ToEventId)), after.Select(l => (l.FromEventId, l.ToEventId)));
        Assert.All(before.Zip(after), pair => Assert.True(!pair.Second.Recorded || pair.First.Recorded));
        Assert.True(after.Count(l => l.Recorded) < before.Count(l => l.Recorded));
        Assert.Equal(0.1, lower.Truth.EventLinkRecordedShare);
    }

    [Fact]
    public void Decoy_burglaries_have_a_speeding_car_close_by_and_chain_events_lie_in_the_period()
    {
        foreach (var pair in Chains.Truth.Decoys!.Where(d => d.Kind == DecoyKind.NearbyBurglaryAndSpeeding))
        {
            var (burglary, speeding) = (Events[pair.Events[0]], Events[pair.Events[1]]);
            Assert.InRange(speeding.OccurredAt - burglary.OccurredAt, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(30));
            Assert.InRange(Meters(burglary, speeding), 250, 3100);
        }

        var locations = Chains.Locations.ToDictionary(l => l.Id);
        Assert.All(Chains.Events, e =>
        {
            Assert.InRange(e.OccurredAt, DatasetGenerator.PeriodStart, DatasetGenerator.PeriodEnd);
            Assert.True(e.CreatedAt >= e.OccurredAt && e.CreatedAt <= DatasetGenerator.PeriodEnd);
            var location = locations[e.LocationId!.Value];
            Assert.True(location.DistanceMetersTo(e.Latitude!.Value, e.Longitude!.Value) <= Location.MatchRadiusMeters);
            Assert.True(location.CreatedAt <= e.CreatedAt);
        });
    }

    private static CrimeEvent Single(EventChainTruth chain, EventType type) =>
        chain.Events.Select(id => Events[id]).Single(e => e.EventType == type);

    /// <summary>"grey Kia Sportage SUV" from a chain note such as "grey Kia Sportage SUV with a tow bar (plate …); …".</summary>
    private static string CarOf(string note) => note.Split(';')[0].Split(" with ")[0].Split(" (")[0];

    private static double Meters(CrimeEvent a, CrimeEvent b)
    {
        const double radius = 6_371_000;
        double Rad(double degrees) => degrees * Math.PI / 180;
        var dLat = Rad(b.Latitude!.Value - a.Latitude!.Value);
        var dLon = Rad(b.Longitude!.Value - a.Longitude!.Value);
        var h = (Math.Sin(dLat / 2) * Math.Sin(dLat / 2))
            + (Math.Cos(Rad(a.Latitude.Value)) * Math.Cos(Rad(b.Latitude.Value)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2));
        return 2 * radius * Math.Asin(Math.Sqrt(h));
    }
}
