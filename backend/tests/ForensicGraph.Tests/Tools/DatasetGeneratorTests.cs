using System.Globalization;
using ForensicGraph.DataGenerator;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Locations;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Tools;

/// <summary>
/// The synthetic dataset: determinism, the 50 m rule in creation order, hidden and
/// late-joiner associations, and the noise that keeps link prediction honest.
/// </summary>
public sealed class DatasetGeneratorTests
{
    private const int EventCount = 2000;
    private const int Seed = 7;

    private static readonly SyntheticDataset Dataset = DatasetGenerator.Generate(EventCount, Seed);

    [Fact]
    public void Same_seed_gives_the_same_dataset()
    {
        var again = DatasetGenerator.Generate(EventCount, Seed);

        Assert.Equal(Dataset.Truth.ToJson(), again.Truth.ToJson());
        Assert.Equal(EventRows(Dataset), EventRows(again));
        Assert.Equal(
            Dataset.Persons.Select(p => (p.Id, p.FirstName, p.LastName, p.CreatedAt)),
            again.Persons.Select(p => (p.Id, p.FirstName, p.LastName, p.CreatedAt)));
        Assert.Equal(
            Dataset.Participants.Select(p => (p.CrimeEventId, p.PersonId, p.Role)),
            again.Participants.Select(p => (p.CrimeEventId, p.PersonId, p.Role)));
        Assert.Equal(
            Dataset.Associations.Select(a => (a.PersonAId, a.PersonBId, a.Type, a.Confidence, a.CreatedAt, a.Note)),
            again.Associations.Select(a => (a.PersonAId, a.PersonBId, a.Type, a.Confidence, a.CreatedAt, a.Note)));
        Assert.Equal(
            Dataset.Links.Select(l => (l.FromEventId, l.ToEventId)),
            again.Links.Select(l => (l.FromEventId, l.ToEventId)));
    }

    [Fact]
    public void Another_seed_gives_another_dataset()
    {
        var other = DatasetGenerator.Generate(EventCount, Seed + 1);

        Assert.Empty(other.Events.Select(e => e.Id).Intersect(Dataset.Events.Select(e => e.Id)));
    }

    [Theory]
    [InlineData(GeneratorArguments.MinEvents)]
    [InlineData(137)]
    [InlineData(EventCount)]
    public void Generates_exactly_the_requested_number_of_events(int count)
    {
        var dataset = count == EventCount ? Dataset : DatasetGenerator.Generate(count, Seed);

        Assert.Equal(count, dataset.Events.Count);
        Assert.Equal(count, dataset.Truth.Events);
    }

    /// <summary>Seeds that might hit an edge case: tiny crews, a series near the period end, a clock change.</summary>
    [Theory]
    [InlineData(200)]
    [InlineData(1000)]
    public void Many_seeds_generate_without_errors(int count)
    {
        for (var seed = 1; seed <= 200; seed++)
        {
            Assert.Equal(count, DatasetGenerator.Generate(count, seed).Events.Count);
        }
    }

    [Fact]
    public void Nothing_happens_or_is_entered_after_the_period_end()
    {
        var (start, end) = (DatasetGenerator.PeriodStart, DatasetGenerator.PeriodEnd);

        Assert.All(Dataset.Events, e =>
        {
            Assert.True(e.OccurredAt >= start && e.OccurredAt < end);
            Assert.InRange(e.CreatedAt, e.OccurredAt, end);
        });
        Assert.All(Dataset.Persons, p => Assert.True(p.CreatedAt <= end));
        Assert.All(Dataset.Locations, l => Assert.True(l.CreatedAt <= end));
        Assert.All(Dataset.Participants, p => Assert.True(p.CreatedAt <= end));
        Assert.All(Dataset.Associations, a => Assert.True(a.CreatedAt <= end));
        Assert.All(Dataset.Links, l => Assert.True(l.CreatedAt <= end));
    }

    [Fact]
    public void Description_shows_the_local_time_of_the_city()
    {
        var zones = new Dictionary<string, string>
        {
            ["Prague"] = "Europe/Prague", ["Brno"] = "Europe/Prague", ["Kyiv"] = "Europe/Kyiv", ["Lviv"] = "Europe/Kyiv",
            ["Berlin"] = "Europe/Berlin", ["Vienna"] = "Europe/Vienna", ["Warsaw"] = "Europe/Warsaw", ["Kraków"] = "Europe/Warsaw",
        };

        Assert.All(Dataset.Events, e =>
        {
            var address = e.Address!;
            var city = address[(address.LastIndexOf(", ", StringComparison.Ordinal) + 2)..];
            var zone = TimeZoneInfo.FindSystemTimeZoneById(zones[city]);
            var local = TimeZoneInfo.ConvertTimeFromUtc(e.OccurredAt, zone);
            Assert.Contains(local.ToString("HH:mm", CultureInfo.InvariantCulture), e.Description, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Without_officers_only_the_officers_are_missing()
    {
        var without = DatasetGenerator.Generate(EventCount, Seed, officers: false);
        var officers = Dataset.Truth.Officers.ToHashSet();

        Assert.NotEmpty(officers);
        Assert.Equal(
            officers,
            Dataset.Participants.Where(p => p.Role == EventRole.Officer).Select(p => p.PersonId).ToHashSet());
        Assert.All(
            Dataset.Participants.Where(p => officers.Contains(p.PersonId)),
            p => Assert.Equal(EventRole.Officer, p.Role));

        Assert.Equal((Dataset.Truth with { Officers = [] }).ToJson(), without.Truth.ToJson());
        Assert.Equal(EventRows(Dataset), EventRows(without));
        Assert.Equal(
            Dataset.Persons.Where(p => !officers.Contains(p.Id)).Select(p => (p.Id, p.FirstName, p.LastName, p.CreatedAt)),
            without.Persons.Select(p => (p.Id, p.FirstName, p.LastName, p.CreatedAt)));
        Assert.Equal(
            Dataset.Participants.Where(p => p.Role != EventRole.Officer).Select(p => (p.CrimeEventId, p.PersonId, p.Role)),
            without.Participants.Select(p => (p.CrimeEventId, p.PersonId, p.Role)));
        Assert.Equal(
            Dataset.Associations.Select(a => (a.PersonAId, a.PersonBId, a.Type, a.CreatedAt, a.Note)),
            without.Associations.Select(a => (a.PersonAId, a.PersonBId, a.Type, a.CreatedAt, a.Note)));
    }

    /// <summary>
    /// A lower recorded share hides more crew associations and changes nothing else: the
    /// sensitivity experiment compares datasets that differ only in what was recorded.
    /// </summary>
    [Fact]
    public void A_lower_recorded_share_only_hides_more_crew_associations()
    {
        var lower = DatasetGenerator.Generate(EventCount, Seed, recordedShare: 0.3);

        Assert.Equal(EventRows(Dataset), EventRows(lower));
        Assert.Equal(
            Dataset.Persons.Select(p => (p.Id, p.FirstName, p.LastName, p.CreatedAt)),
            lower.Persons.Select(p => (p.Id, p.FirstName, p.LastName, p.CreatedAt)));
        Assert.Equal(
            Dataset.Participants.Select(p => (p.CrimeEventId, p.PersonId, p.Role)),
            lower.Participants.Select(p => (p.CrimeEventId, p.PersonId, p.Role)));
        Assert.Equal(
            Dataset.Links.Select(l => (l.FromEventId, l.ToEventId, l.CreatedAt)),
            lower.Links.Select(l => (l.FromEventId, l.ToEventId, l.CreatedAt)));
        Assert.Equal(Dataset.Truth.NoiseAssociations, lower.Truth.NoiseAssociations);
        Assert.Equal(0.3, lower.Truth.RecordedShare);
        Assert.Null(Dataset.Truth.RecordedShare);

        var before = Dataset.Associations.ToDictionary(a => (a.PersonAId, a.PersonBId));
        var after = lower.Associations.ToDictionary(a => (a.PersonAId, a.PersonBId));
        Assert.True(after.Count < before.Count);
        Assert.All(after, kv =>
        {
            // Every association still recorded is the same one as by default.
            var original = before[kv.Key];
            Assert.Equal(
                (original.Type, original.Confidence, original.Note, original.CreatedAt),
                (kv.Value.Type, kv.Value.Confidence, kv.Value.Note, kv.Value.CreatedAt));
        });

        var hiddenBefore = Dataset.Truth.HiddenAssociations.Select(h => (h.PersonAId, h.PersonBId)).ToHashSet();
        var hiddenAfter = lower.Truth.HiddenAssociations.Select(h => (h.PersonAId, h.PersonBId)).ToHashSet();
        Assert.Superset(hiddenBefore, hiddenAfter);
        Assert.All(before.Keys.Except(after.Keys), pair => Assert.Contains(pair, hiddenAfter));

        var crewRecorded = (double)lower.Associations.Count - lower.Truth.NoiseAssociations.Count;
        var crewPairs = crewRecorded + lower.Truth.HiddenAssociations.Count(h => h.Reason == HiddenReason.Unrecorded);
        Assert.InRange(crewRecorded / crewPairs, 0.25, 0.35);
    }

    [Fact]
    public void Recorded_share_one_hides_only_late_joiners()
    {
        var all = DatasetGenerator.Generate(EventCount, Seed, recordedShare: 1);

        Assert.All(all.Truth.HiddenAssociations, h => Assert.Equal(HiddenReason.LateJoiner, h.Reason));
        Assert.Equal(Dataset.Truth.NoiseAssociations, all.Truth.NoiseAssociations);
    }

    [Fact]
    public void Every_event_is_within_50_m_of_its_location()
    {
        var locations = Dataset.Locations.ToDictionary(l => l.Id);

        Assert.All(Dataset.Events, e =>
        {
            var location = locations[e.LocationId!.Value];
            Assert.True(location.DistanceMetersTo(e.Latitude!.Value, e.Longitude!.Value) <= Location.MatchRadiusMeters);
        });
    }

    /// <summary>
    /// Replays the application's rule over all locations, without the grid, in the
    /// order the events were created: the same events must end up at the same places.
    /// </summary>
    [Fact]
    public void Locations_match_the_application_rule_in_creation_order()
    {
        var byId = Dataset.Locations.ToDictionary(l => l.Id);
        var known = new List<Location>();

        foreach (var e in Dataset.Events.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id))
        {
            var nearest = Location.FindNearest(known, e.Latitude!.Value, e.Longitude!.Value);
            if (nearest is null)
            {
                var created = byId[e.LocationId!.Value];
                Assert.DoesNotContain(created, known);
                Assert.Equal((e.Latitude, e.Longitude), (created.Latitude, created.Longitude));
                Assert.Equal(e.CreatedAt, created.CreatedAt);
                known.Add(created);
            }
            else
            {
                Assert.Equal(nearest.Id, e.LocationId);
            }
        }

        Assert.Equal(Dataset.Locations.Count, known.Count);
    }

    [Fact]
    public void References_point_to_generated_rows()
    {
        var persons = Dataset.Persons.Select(p => p.Id).ToHashSet();
        var events = Dataset.Events.Select(e => e.Id).ToHashSet();

        Assert.All(Dataset.Participants, p => Assert.Contains(p.PersonId, persons));
        Assert.All(Dataset.Participants, p => Assert.Contains(p.CrimeEventId, events));
        Assert.All(Dataset.Links, l => Assert.True(events.Contains(l.FromEventId) && events.Contains(l.ToEventId)));
        Assert.All(Dataset.Associations, a => Assert.True(persons.Contains(a.PersonAId) && persons.Contains(a.PersonBId)));
        Assert.All(Dataset.Truth.Crews.SelectMany(c => c.Members), m => Assert.Contains(m.PersonId, persons));
        Assert.All(Dataset.Truth.Crews.SelectMany(c => c.Events), id => Assert.Contains(id, events));
    }

    [Fact]
    public void Hidden_associations_are_not_recorded()
    {
        var recorded = Dataset.Associations.Select(a => (a.PersonAId, a.PersonBId)).ToHashSet();

        Assert.Contains(Dataset.Truth.HiddenAssociations, h => h.Reason == HiddenReason.Unrecorded);
        Assert.All(Dataset.Truth.HiddenAssociations, h => Assert.DoesNotContain((h.PersonAId, h.PersonBId), recorded));
    }

    [Fact]
    public void Late_joiners_appear_only_after_joining_and_all_their_crew_links_are_hidden()
    {
        var occurredAt = Dataset.Events.ToDictionary(e => e.Id, e => e.OccurredAt);
        var joiners = Dataset.Truth.Crews
            .SelectMany(c => c.Members.Where(m => m.JoinedAt is not null).Select(m => (Crew: c, Member: m)))
            .ToList();

        Assert.NotEmpty(joiners);
        foreach (var (crew, joiner) in joiners)
        {
            var joinedAt = joiner.JoinedAt!.Value;
            Assert.InRange(joinedAt, DatasetGenerator.PeriodEnd.AddDays(-120), DatasetGenerator.PeriodEnd.AddDays(-30));
            var theirEvents = Dataset.Participants.Where(p => p.PersonId == joiner.PersonId).ToList();
            Assert.NotEmpty(theirEvents);
            Assert.All(theirEvents, p => Assert.True(occurredAt[p.CrimeEventId] >= joinedAt));

            var hidden = Dataset.Truth.HiddenAssociations
                .Where(h => h.PersonAId == joiner.PersonId || h.PersonBId == joiner.PersonId)
                .ToList();
            Assert.Equal(crew.Members.Count - 1, hidden.Count);
            Assert.All(hidden, h =>
            {
                Assert.Equal(HiddenReason.LateJoiner, h.Reason);
                Assert.True(h.FirstSeenTogether is null || h.FirstSeenTogether >= joinedAt);
            });
        }
    }

    [Fact]
    public void Recorded_associations_and_co_appearances_include_noise_outside_crews()
    {
        var crewOf = Dataset.Truth.Crews
            .SelectMany(c => c.Members.Select(m => (m.PersonId, c.Id)))
            .ToDictionary(x => x.PersonId, x => x.Id);
        bool SameCrew(Guid a, Guid b) =>
            crewOf.TryGetValue(a, out var x) && crewOf.TryGetValue(b, out var y) && x == y;

        var noise = Dataset.Associations.Where(a => !SameCrew(a.PersonAId, a.PersonBId)).ToList();
        Assert.Equal(
            noise.Select(a => (a.PersonAId, a.PersonBId, a.Type)).ToHashSet(),
            Dataset.Truth.NoiseAssociations.Select(n => (n.PersonAId, n.PersonBId, n.Type)).ToHashSet());
        Assert.Contains(noise, a => !crewOf.ContainsKey(a.PersonAId) && !crewOf.ContainsKey(a.PersonBId));
        Assert.Contains(noise, a => crewOf.ContainsKey(a.PersonAId) || crewOf.ContainsKey(a.PersonBId));
        Assert.Contains(noise, a => a.Type == AssociationType.Family);
        Assert.Contains(noise, a => a.Type == AssociationType.Friend);
        Assert.Contains(noise, a => a.Type == AssociationType.PhoneContact);
        Assert.Contains(Dataset.Associations, a => SameCrew(a.PersonAId, a.PersonBId) && a.Type != AssociationType.Accomplice);

        var associated = Dataset.Associations.Select(a => (a.PersonAId, a.PersonBId)).ToHashSet();
        var offenderPairs = Dataset.Participants
            .Where(p => p.Role is EventRole.Suspect or EventRole.Perpetrator)
            .GroupBy(p => p.CrimeEventId)
            .SelectMany(g => g.SelectMany(a => g.Where(b => a.PersonId.CompareTo(b.PersonId) < 0)
                .Select(b => (a.PersonId, b.PersonId))));
        Assert.Contains(offenderPairs, pair => !SameCrew(pair.Item1, pair.Item2) && !associated.Contains(pair));
    }

    [Fact]
    public void Associations_have_template_notes_and_some_have_none()
    {
        var templates = new Dictionary<AssociationType, string[]>
        {
            [AssociationType.Family] = ["Siblings", "Cousins"],
            [AssociationType.Friend] = ["Known from school", "Seen together regularly"],
            [AssociationType.PhoneContact] = ["Frequent calls in phone records"],
            [AssociationType.Accomplice] = ["Acted together in earlier incidents"],
            [AssociationType.BusinessContact] = ["Business dealings"],
        };

        Assert.All(Dataset.Associations, a =>
        {
            if (a.Note is not null) Assert.Contains(a.Note, templates[a.Type]);
            if (!templates.ContainsKey(a.Type)) Assert.Null(a.Note);
        });
        Assert.Contains(Dataset.Associations, a => a.Note is null && templates.ContainsKey(a.Type));
        foreach (var type in new[] { AssociationType.Accomplice, AssociationType.Family, AssociationType.Friend, AssociationType.PhoneContact })
        {
            Assert.Contains(Dataset.Associations, a => a.Type == type && a.Note is not null);
        }
    }

    [Fact]
    public void Series_events_share_type_and_are_close()
    {
        var events = Dataset.Events.ToDictionary(e => e.Id);

        Assert.NotEmpty(Dataset.Truth.Series);
        Assert.All(Dataset.Truth.Series, s =>
        {
            Assert.InRange(s.Events.Count, 3, 8);
            var members = s.Events.Select(id => events[id]).ToList();
            Assert.All(members, e => Assert.Equal(s.EventType, e.EventType));
            Assert.True(members.Zip(members.Skip(1)).All(p => p.First.OccurredAt < p.Second.OccurredAt));
            var first = members[0];
            Assert.All(members, e => Assert.True(
                GeoMath.HaversineMeters(first.Latitude!.Value, first.Longitude!.Value, e.Latitude!.Value, e.Longitude!.Value) <= 600));
        });
    }

    private static IEnumerable<(Guid, string, string?, DateTime, DateTime, double?, double?, Guid?)> EventRows(
        SyntheticDataset dataset) =>
        dataset.Events.Select(e =>
            (e.Id, e.Title, e.Description, e.OccurredAt, e.CreatedAt, e.Latitude, e.Longitude, e.LocationId));
}
