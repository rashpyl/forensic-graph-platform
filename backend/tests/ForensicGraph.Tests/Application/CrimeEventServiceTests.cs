using ForensicGraph.Application.Common;
using ForensicGraph.Application.CrimeEvents;
using ForensicGraph.Application.Locations;
using ForensicGraph.Application.Persons;
using ForensicGraph.Domain.CrimeEvents;
using ForensicGraph.Domain.Locations;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Application;

public class CrimeEventServiceTests
{
    private static readonly DateTime Now = new(2026, 6, 27, 10, 30, 0, DateTimeKind.Utc);

    private static CrimeEventWriteDto ValidWrite(DateTime? occurredAt = null) => new()
    {
        Title = "Break-in",
        EventType = EventType.Burglary,
        Description = "Rear door forced.",
        Address = "Main St. 42",
        OccurredAt = occurredAt ?? Now.AddDays(-1),
        Severity = 3,
        Latitude = 50.0619,
        Longitude = 19.9368,
    };

    private static Person SamplePerson(TestTimeProvider time)
    {
        return Person.Create(
            id: Guid.NewGuid(),
            firstName: "Anna",
            lastName: "Nováková",
            citizenships: new[] { "CZ" },
            passportNumbers: new[] { "P123" },
            phones: null,
            physicalDescription: null,
            nowUtc: time.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task CreateAsync_sets_created_and_updated_to_current_utc()
    {
        var (service, repo, _, _) = BuildService();

        var dto = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        Assert.Equal(Now, dto.CreatedAt);
        Assert.Equal(Now, dto.UpdatedAt);
        Assert.NotEqual(Guid.Empty, dto.Id);
        Assert.Contains($"Add:{dto.Id}", repo.Operations);
        Assert.Contains("SaveChanges", repo.Operations);
    }

    [Fact]
    public async Task CreateAsync_persists_entity_via_repository()
    {
        var (service, repo, _, _) = BuildService();

        var dto = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        Assert.True(repo.Store.ContainsKey(dto.Id));
    }

    [Fact]
    public async Task GetAsync_returns_dto_for_existing_id()
    {
        var (service, _, _, _) = BuildService();
        var created = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var fetched = await service.GetAsync(created.Id, CancellationToken.None);

        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal(created.Title, fetched.Title);
        Assert.Empty(fetched.Persons);
        Assert.Empty(fetched.Links);
    }

    [Fact]
    public async Task GetAsync_throws_NotFound_for_unknown_id()
    {
        var (service, _, _, _) = BuildService();

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.GetAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task UpdateAsync_with_stale_version_throws_Conflict_and_keeps_data()
    {
        var (service, repo, _, _) = BuildService();
        var created = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var stale = ValidWrite() with { Title = "Overwritten", Version = created.Version + 1 };

        await Assert.ThrowsAsync<ConflictException>(
            () => service.UpdateAsync(created.Id, stale, CancellationToken.None));
        Assert.NotEqual("Overwritten", repo.Store[created.Id].Title);
    }

    [Fact]
    public async Task UpdateAsync_with_current_version_succeeds()
    {
        var (service, _, _, _) = BuildService();
        var created = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var updated = await service.UpdateAsync(
            created.Id, ValidWrite() with { Title = "Edited", Version = created.Version }, CancellationToken.None);

        Assert.Equal("Edited", updated.Title);
    }

    [Fact]
    public async Task UpdateAsync_bumps_UpdatedAt_but_keeps_CreatedAt()
    {
        var (service, _, _, time) = BuildService();
        var created = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        time.Advance(TimeSpan.FromHours(2));
        var updated = await service.UpdateAsync(
            created.Id,
            ValidWrite() with { Title = "Break-in (revised)" },
            CancellationToken.None);

        Assert.Equal(created.CreatedAt, updated.CreatedAt);
        Assert.Equal(Now.AddHours(2), updated.UpdatedAt);
        Assert.Equal("Break-in (revised)", updated.Title);
    }

    [Fact]
    public async Task UpdateAsync_throws_NotFound_for_unknown_id()
    {
        var (service, _, _, _) = BuildService();

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.UpdateAsync(Guid.NewGuid(), ValidWrite(), CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsync_removes_entity_and_calls_SaveChanges()
    {
        var (service, repo, _, _) = BuildService();
        var created = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        await service.DeleteAsync(created.Id, CancellationToken.None);

        Assert.False(repo.Store.ContainsKey(created.Id));
        Assert.Contains($"Remove:{created.Id}", repo.Operations);
        Assert.Equal(2, repo.Operations.Count(op => op == "SaveChanges"));
    }

    [Fact]
    public async Task DeleteAsync_throws_NotFound_for_unknown_id()
    {
        var (service, _, _, _) = BuildService();

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.DeleteAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task ListAsync_applies_default_page_and_page_size()
    {
        var (service, _, _, _) = BuildService();
        await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var result = await service.ListAsync(new CrimeEventListQuery(), CancellationToken.None);

        Assert.Equal(CrimeEventListQuery.DefaultPage, result.Page);
        Assert.Equal(CrimeEventListQuery.DefaultPageSize, result.PageSize);
        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.Items);
    }

    [Fact]
    public async Task ListAsync_caps_page_size_at_200()
    {
        var (service, _, _, _) = BuildService();

        var result = await service.ListAsync(
            new CrimeEventListQuery { PageSize = 1000 },
            CancellationToken.None);

        Assert.Equal(CrimeEventListQuery.MaxPageSize, result.PageSize);
    }

    // ---- AssignPersonAsync -------------------------------------------------

    [Fact]
    public async Task AssignPersonAsync_persists_the_join_row()
    {
        var (service, repo, personRepo, time) = BuildService();
        var evt = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var person = SamplePerson(time);
        personRepo.Store[person.Id] = person;

        await service.AssignPersonAsync(evt.Id, person.Id, EventRole.Victim, CancellationToken.None);

        Assert.Contains(repo.PersonAssignments,
            a => a.CrimeEventId == evt.Id && a.PersonId == person.Id && a.Role == EventRole.Victim);
    }

    [Fact]
    public async Task AssignPersonAsync_throws_NotFound_when_event_missing()
    {
        var (service, _, personRepo, time) = BuildService();
        var person = SamplePerson(time);
        personRepo.Store[person.Id] = person;

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.AssignPersonAsync(Guid.NewGuid(), person.Id, EventRole.Witness, CancellationToken.None));
    }

    [Fact]
    public async Task AssignPersonAsync_throws_NotFound_when_person_missing()
    {
        var (service, _, _, _) = BuildService();
        var evt = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.AssignPersonAsync(evt.Id, Guid.NewGuid(), EventRole.Victim, CancellationToken.None));
    }

    [Fact]
    public async Task AssignPersonAsync_throws_Conflict_on_duplicate_role()
    {
        var (service, _, personRepo, time) = BuildService();
        var evt = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var person = SamplePerson(time);
        personRepo.Store[person.Id] = person;

        await service.AssignPersonAsync(evt.Id, person.Id, EventRole.Suspect, CancellationToken.None);

        await Assert.ThrowsAsync<ConflictException>(
            () => service.AssignPersonAsync(evt.Id, person.Id, EventRole.Suspect, CancellationToken.None));
    }

    [Fact]
    public async Task AssignPersonAsync_allows_same_person_different_role()
    {
        var (service, repo, personRepo, time) = BuildService();
        var evt = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var person = SamplePerson(time);
        personRepo.Store[person.Id] = person;

        await service.AssignPersonAsync(evt.Id, person.Id, EventRole.Suspect, CancellationToken.None);
        await service.AssignPersonAsync(evt.Id, person.Id, EventRole.Witness, CancellationToken.None);

        Assert.Equal(2, repo.PersonAssignments.Count);
    }

    // ---- UnassignPersonAsync ----------------------------------------------

    [Fact]
    public async Task UnassignPersonAsync_removes_only_the_specified_role()
    {
        var (service, repo, personRepo, time) = BuildService();
        var evt = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var person = SamplePerson(time);
        personRepo.Store[person.Id] = person;
        await service.AssignPersonAsync(evt.Id, person.Id, EventRole.Suspect, CancellationToken.None);
        await service.AssignPersonAsync(evt.Id, person.Id, EventRole.Witness, CancellationToken.None);

        await service.UnassignPersonAsync(evt.Id, person.Id, EventRole.Suspect, CancellationToken.None);

        Assert.DoesNotContain(repo.PersonAssignments, a => a.Role == EventRole.Suspect);
        Assert.Contains(repo.PersonAssignments, a => a.Role == EventRole.Witness);
    }

    [Fact]
    public async Task UnassignPersonAsync_throws_NotFound_when_assignment_missing()
    {
        var (service, _, _, _) = BuildService();
        var evt = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.UnassignPersonAsync(evt.Id, Guid.NewGuid(), EventRole.Victim, CancellationToken.None));
    }

    // ---- LinkEventAsync ----------------------------------------------------

    [Fact]
    public async Task LinkEventAsync_persists_the_link()
    {
        var (service, repo, _, _) = BuildService();
        var e1 = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var e2 = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        await service.LinkEventAsync(e1.Id, e2.Id, "same car", CancellationToken.None);

        Assert.Contains(repo.Links, l => l.FromEventId == e1.Id && l.ToEventId == e2.Id);
    }

    [Fact]
    public async Task LinkEventAsync_throws_Conflict_on_self_link()
    {
        var (service, _, _, _) = BuildService();
        var e = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        await Assert.ThrowsAsync<ConflictException>(
            () => service.LinkEventAsync(e.Id, e.Id, null, CancellationToken.None));
    }

    [Fact]
    public async Task LinkEventAsync_throws_NotFound_when_source_missing()
    {
        var (service, _, _, _) = BuildService();
        var e = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.LinkEventAsync(Guid.NewGuid(), e.Id, null, CancellationToken.None));
    }

    [Fact]
    public async Task LinkEventAsync_throws_NotFound_when_target_missing()
    {
        var (service, _, _, _) = BuildService();
        var e = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.LinkEventAsync(e.Id, Guid.NewGuid(), null, CancellationToken.None));
    }

    [Fact]
    public async Task LinkEventAsync_throws_Conflict_on_duplicate()
    {
        var (service, _, _, _) = BuildService();
        var e1 = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var e2 = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        await service.LinkEventAsync(e1.Id, e2.Id, null, CancellationToken.None);

        await Assert.ThrowsAsync<ConflictException>(
            () => service.LinkEventAsync(e1.Id, e2.Id, null, CancellationToken.None));
    }

    [Fact]
    public async Task LinkEventAsync_throws_Conflict_on_duplicate_in_reverse_order()
    {
        var (service, repo, _, _) = BuildService();
        var e1 = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var e2 = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        await service.LinkEventAsync(e1.Id, e2.Id, null, CancellationToken.None);

        await Assert.ThrowsAsync<ConflictException>(
            () => service.LinkEventAsync(e2.Id, e1.Id, null, CancellationToken.None));
        Assert.Single(repo.Links);
    }

    // ---- UnlinkEventAsync -------------------------------------------------

    [Fact]
    public async Task UnlinkEventAsync_removes_the_link()
    {
        var (service, repo, _, _) = BuildService();
        var e1 = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var e2 = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        await service.LinkEventAsync(e1.Id, e2.Id, null, CancellationToken.None);

        await service.UnlinkEventAsync(e1.Id, e2.Id, CancellationToken.None);

        Assert.DoesNotContain(repo.Links, l => l.FromEventId == e1.Id && l.ToEventId == e2.Id);
    }

    [Fact]
    public async Task UnlinkEventAsync_throws_NotFound_when_link_missing()
    {
        var (service, _, _, _) = BuildService();
        var e1 = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var e2 = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.UnlinkEventAsync(e1.Id, e2.Id, CancellationToken.None));
    }

    // ---- Detail projection -------------------------------------------------

    [Fact]
    public async Task GetAsync_populates_persons_and_links()
    {
        var (service, _, personRepo, time) = BuildService();
        var e1 = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var e2 = await service.CreateAsync(ValidWrite() with { Title = "Chase down alley" }, CancellationToken.None);
        var person = SamplePerson(time);
        personRepo.Store[person.Id] = person;
        await service.AssignPersonAsync(e1.Id, person.Id, EventRole.Witness, CancellationToken.None);
        await service.LinkEventAsync(e1.Id, e2.Id, "same suspect", CancellationToken.None);

        var detail = await service.GetAsync(e1.Id, CancellationToken.None);

        Assert.Single(detail.Persons);
        Assert.Equal("Anna", detail.Persons[0].FirstName);
        Assert.Equal(EventRole.Witness, detail.Persons[0].Role);
        Assert.Single(detail.Links);
        Assert.Equal(e2.Id, detail.Links[0].ToEventId);
        Assert.Equal(e2.Id, detail.Links[0].OtherEventId);
        Assert.Equal("Chase down alley", detail.Links[0].OtherEventTitle);
        Assert.Equal("same suspect", detail.Links[0].Note);
    }

    [Fact]
    public async Task GetAsync_includes_incoming_links_from_the_peer_side()
    {
        var (service, _, _, _) = BuildService();
        var e1 = await service.CreateAsync(ValidWrite() with { Title = "First reported" }, CancellationToken.None);
        var e2 = await service.CreateAsync(ValidWrite() with { Title = "Related later" }, CancellationToken.None);
        // e1 links to e2; when we open e2, the link must still show up.
        await service.LinkEventAsync(e1.Id, e2.Id, "same suspect", CancellationToken.None);

        var detailFromPeer = await service.GetAsync(e2.Id, CancellationToken.None);

        Assert.Single(detailFromPeer.Links);
        var link = detailFromPeer.Links[0];
        Assert.Equal(e1.Id, link.FromEventId);
        Assert.Equal(e2.Id, link.ToEventId);
        Assert.Equal(e1.Id, link.OtherEventId);
        Assert.Equal("First reported", link.OtherEventTitle);
    }

    // ---- Locations (50 m rule) ---------------------------------------------

    // Offsets from ValidWrite's point (50.0619, 19.9368): 0.0003° of latitude ≈ 33 m.
    private static CrimeEventWriteDto WriteAt(double latitude, double longitude) =>
        ValidWrite() with { Latitude = latitude, Longitude = longitude };

    [Fact]
    public async Task CreateAsync_creates_location_at_event_coordinates()
    {
        var (service, repo, _, _) = BuildService();

        var dto = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var location = Assert.Single(repo.Locations.Store.Values);
        Assert.Equal(location.Id, dto.LocationId);
        Assert.Equal((50.0619, 19.9368), (location.Latitude, location.Longitude));
        Assert.Equal("Main St. 42", location.Address);
    }

    [Fact]
    public async Task CreateAsync_reuses_location_within_50_metres()
    {
        var (service, repo, _, _) = BuildService();
        var first = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var second = await service.CreateAsync(WriteAt(50.0622, 19.9368), CancellationToken.None);

        Assert.Equal(first.LocationId, second.LocationId);
        Assert.Single(repo.Locations.Store);
    }

    [Fact]
    public async Task CreateAsync_creates_new_location_beyond_50_metres()
    {
        var (service, repo, _, _) = BuildService();
        var first = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var second = await service.CreateAsync(WriteAt(50.0625, 19.9368), CancellationToken.None);

        Assert.NotEqual(first.LocationId, second.LocationId);
        Assert.Equal(2, repo.Locations.Store.Count);
    }

    [Fact]
    public async Task CreateAsync_without_coordinates_has_no_location()
    {
        var (service, repo, _, _) = BuildService();

        var dto = await service.CreateAsync(
            ValidWrite() with { Latitude = null, Longitude = null }, CancellationToken.None);

        Assert.Null(dto.LocationId);
        Assert.Empty(repo.Locations.Store);
    }

    [Fact]
    public async Task UpdateAsync_with_same_coordinates_keeps_location()
    {
        var (service, repo, _, _) = BuildService();
        var created = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var updated = await service.UpdateAsync(
            created.Id, ValidWrite() with { Title = "Renamed" }, CancellationToken.None);

        Assert.Equal(created.LocationId, updated.LocationId);
        Assert.Single(repo.Locations.Store);
    }

    [Fact]
    public async Task UpdateAsync_moving_the_only_event_away_deletes_its_old_location()
    {
        var (service, repo, _, _) = BuildService();
        var created = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var updated = await service.UpdateAsync(created.Id, WriteAt(50.07, 19.94), CancellationToken.None);

        var location = Assert.Single(repo.Locations.Store.Values);
        Assert.Equal(location.Id, updated.LocationId);
        Assert.NotEqual(created.LocationId, updated.LocationId);
    }

    [Fact]
    public async Task UpdateAsync_moving_one_of_two_events_keeps_the_shared_location()
    {
        var (service, repo, _, _) = BuildService();
        var moved = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var staying = await service.CreateAsync(WriteAt(50.0622, 19.9368), CancellationToken.None);

        await service.UpdateAsync(moved.Id, WriteAt(50.07, 19.94), CancellationToken.None);

        Assert.Equal(2, repo.Locations.Store.Count);
        Assert.True(repo.Locations.Store.ContainsKey(staying.LocationId!.Value));
    }

    [Fact]
    public async Task UpdateAsync_removing_coordinates_detaches_and_deletes_location()
    {
        var (service, repo, _, _) = BuildService();
        var created = await service.CreateAsync(ValidWrite(), CancellationToken.None);

        var updated = await service.UpdateAsync(
            created.Id, ValidWrite() with { Latitude = null, Longitude = null }, CancellationToken.None);

        Assert.Null(updated.LocationId);
        Assert.Empty(repo.Locations.Store);
    }

    [Fact]
    public async Task DeleteAsync_deletes_location_only_with_its_last_event()
    {
        var (service, repo, _, _) = BuildService();
        var first = await service.CreateAsync(ValidWrite(), CancellationToken.None);
        var second = await service.CreateAsync(WriteAt(50.0622, 19.9368), CancellationToken.None);

        await service.DeleteAsync(first.Id, CancellationToken.None);
        Assert.Single(repo.Locations.Store);

        await service.DeleteAsync(second.Id, CancellationToken.None);
        Assert.Empty(repo.Locations.Store);
    }

    [Fact]
    public async Task LocationService_returns_events_20_m_apart_together_newest_first()
    {
        var (service, repo, _, _) = BuildService();
        var older = await service.CreateAsync(ValidWrite(Now.AddDays(-3)), CancellationToken.None);
        var newer = await service.CreateAsync(
            WriteAt(50.06208, 19.9368) with { OccurredAt = Now.AddDays(-1) }, CancellationToken.None);

        var location = await new LocationService(repo.Locations).GetAsync(older.LocationId!.Value, CancellationToken.None);

        Assert.Equal(older.LocationId, newer.LocationId);
        Assert.Equal(new[] { newer.Id, older.Id }, location.Events.Select(e => e.Id));
        Assert.Equal(EventType.Burglary, location.Events[0].EventType);
    }

    [Fact]
    public async Task LocationService_throws_NotFound_for_unknown_id()
    {
        var (_, repo, _, _) = BuildService();

        await Assert.ThrowsAsync<NotFoundException>(
            () => new LocationService(repo.Locations).GetAsync(Guid.NewGuid(), CancellationToken.None));
    }

    // ---- Test infrastructure ----------------------------------------------

    [Theory]
    [InlineData(250, false)]
    [InlineData(MapPointsQuery.MaxPoints + 1, true)]
    public async Task ListMapPointsAsync_caps_points_and_flags_truncation(int available, bool truncated)
    {
        var (service, repo, _, _) = BuildService();
        repo.AvailableMapPoints = available;

        var result = await service.ListMapPointsAsync(new MapPointsQuery(), CancellationToken.None);

        Assert.Equal(Math.Min(available, MapPointsQuery.MaxPoints), result.Items.Count);
        Assert.Equal(truncated, result.Truncated);
    }

    private static (CrimeEventService Service,
                    StubCrimeEventRepository Repo,
                    StubPersonRepository PersonRepo,
                    TestTimeProvider Time)
        BuildService()
    {
        var time = new TestTimeProvider(Now);
        var personRepo = new StubPersonRepository();
        var repo = new StubCrimeEventRepository();
        var service = new CrimeEventService(repo, personRepo, repo.Locations, time);
        return (service, repo, personRepo, time);
    }

    private sealed class TestTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public TestTimeProvider(DateTime utcNow)
        {
            _utcNow = new DateTimeOffset(utcNow, TimeSpan.Zero);
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan amount) => _utcNow = _utcNow.Add(amount);
    }

    private sealed class StubCrimeEventRepository : ICrimeEventRepository
    {
        public Dictionary<Guid, CrimeEvent> Store { get; } = new();
        public List<EventPerson> PersonAssignments { get; } = new();
        public List<EventLink> Links { get; } = new();
        public List<string> Operations { get; } = new();
        public StubLocationRepository Locations { get; }

        public StubCrimeEventRepository()
        {
            Locations = new StubLocationRepository(this);
        }

        public Task<CrimeEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        {
            Store.TryGetValue(id, out var entity);
            return Task.FromResult(entity);
        }

        public Task<CrimeEvent?> GetByIdWithDetailsAsync(Guid id, CancellationToken cancellationToken)
        {
            if (!Store.TryGetValue(id, out var entity))
            {
                return Task.FromResult<CrimeEvent?>(null);
            }

            // The stub uses the aggregate's private navigation lists via reflection to
            // synchronise with our test-tracked join collections, so GetAsync can
            // project persons and links realistically.
            SyncNavigations(entity);
            return Task.FromResult<CrimeEvent?>(entity);
        }

        public Task<(IReadOnlyList<CrimeEvent> Items, int TotalCount)> ListAsync(
            CrimeEventListQuery query,
            CancellationToken cancellationToken)
        {
            var list = Store.Values.ToList();
            return Task.FromResult<(IReadOnlyList<CrimeEvent>, int)>((list, list.Count));
        }

        /// <summary>How many matching map points the stub pretends the database has.</summary>
        public int AvailableMapPoints { get; set; }

        public Task<IReadOnlyList<MapPointDto>> ListMapPointsAsync(
            MapPointsQuery query,
            int take,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<MapPointDto> points = Enumerable.Range(0, Math.Min(AvailableMapPoints, take))
                .Select(_ => new MapPointDto { Id = Guid.NewGuid() })
                .ToList();
            return Task.FromResult(points);
        }

        public Task<IReadOnlyDictionary<Guid, string>> GetTitlesAsync(
            IEnumerable<Guid> ids,
            CancellationToken cancellationToken)
        {
            var set = new HashSet<Guid>(ids);
            IReadOnlyDictionary<Guid, string> dict = Store.Values
                .Where(e => set.Contains(e.Id))
                .ToDictionary(e => e.Id, e => e.Title);
            return Task.FromResult(dict);
        }

        public Task AddAsync(CrimeEvent entity, CancellationToken cancellationToken)
        {
            Store[entity.Id] = entity;
            Operations.Add($"Add:{entity.Id}");
            return Task.CompletedTask;
        }

        public Task UpdateAsync(CrimeEvent entity, CancellationToken cancellationToken)
        {
            Store[entity.Id] = entity;
            Operations.Add($"Update:{entity.Id}");
            return Task.CompletedTask;
        }

        public Task RemoveAsync(CrimeEvent entity, CancellationToken cancellationToken)
        {
            Store.Remove(entity.Id);
            Operations.Add($"Remove:{entity.Id}");
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken)
        {
            return Task.FromResult(Store.ContainsKey(id));
        }

        public Task AddPersonAssignmentAsync(EventPerson assignment, CancellationToken cancellationToken)
        {
            PersonAssignments.Add(assignment);
            Operations.Add($"Assign:{assignment.CrimeEventId}:{assignment.PersonId}:{assignment.Role}");
            return Task.CompletedTask;
        }

        public Task RemovePersonAssignmentAsync(
            Guid crimeEventId,
            Guid personId,
            EventRole role,
            CancellationToken cancellationToken)
        {
            PersonAssignments.RemoveAll(a =>
                a.CrimeEventId == crimeEventId && a.PersonId == personId && a.Role == role);
            Operations.Add($"Unassign:{crimeEventId}:{personId}:{role}");
            return Task.CompletedTask;
        }

        public Task AddLinkAsync(EventLink link, CancellationToken cancellationToken)
        {
            Links.Add(link);
            Operations.Add($"Link:{link.FromEventId}->{link.ToEventId}");
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<EventLink>> GetIncomingLinksAsync(
            Guid toEventId,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<EventLink> incoming = Links
                .Where(l => l.ToEventId == toEventId)
                .ToList();
            return Task.FromResult(incoming);
        }

        public Task RemoveLinkAsync(Guid fromEventId, Guid toEventId, CancellationToken cancellationToken)
        {
            Links.RemoveAll(l => l.FromEventId == fromEventId && l.ToEventId == toEventId);
            Operations.Add($"Unlink:{fromEventId}->{toEventId}");
            return Task.CompletedTask;
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            Operations.Add("SaveChanges");
            return Task.FromResult(1);
        }

        private void SyncNavigations(CrimeEvent entity)
        {
            var personsField = typeof(CrimeEvent).GetField("_persons",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var linksField = typeof(CrimeEvent).GetField("_outgoingLinks",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

            var personsList = (List<EventPerson>)personsField.GetValue(entity)!;
            personsList.Clear();
            personsList.AddRange(PersonAssignments.Where(a => a.CrimeEventId == entity.Id));

            var linksList = (List<EventLink>)linksField.GetValue(entity)!;
            linksList.Clear();
            linksList.AddRange(Links.Where(l => l.FromEventId == entity.Id));
        }
    }

    private sealed class StubPersonRepository : IPersonRepository
    {
        public Dictionary<Guid, Person> Store { get; } = new();

        public Task<Person?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        {
            Store.TryGetValue(id, out var entity);
            return Task.FromResult(entity);
        }

        public Task<IReadOnlyList<Person>> GetManyAsync(
            IEnumerable<Guid> ids,
            CancellationToken cancellationToken)
        {
            var set = new HashSet<Guid>(ids);
            IReadOnlyList<Person> result = Store.Values.Where(p => set.Contains(p.Id)).ToList();
            return Task.FromResult(result);
        }

        public Task<(IReadOnlyList<PersonListRow> Items, int TotalCount)> ListAsync(
            PersonListQuery query,
            CancellationToken cancellationToken)
        {
            var list = Store.Values.Select(p => new PersonListRow(p, 0, null)).ToList();
            return Task.FromResult<(IReadOnlyList<PersonListRow>, int)>((list, list.Count));
        }

        public Task AddAsync(Person entity, CancellationToken cancellationToken)
        {
            Store[entity.Id] = entity;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(Person entity, CancellationToken cancellationToken)
        {
            Store[entity.Id] = entity;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(Person entity, CancellationToken cancellationToken)
        {
            Store.Remove(entity.Id);
            return Task.CompletedTask;
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(1);
        }
    }

    private sealed class StubLocationRepository : ILocationRepository
    {
        private readonly StubCrimeEventRepository _events;

        public StubLocationRepository(StubCrimeEventRepository events)
        {
            _events = events;
        }

        public Dictionary<Guid, Location> Store { get; } = new();

        public Task<IReadOnlyList<Location>> FindInBoxAsync(GeoBox box, CancellationToken cancellationToken)
        {
            IReadOnlyList<Location> found = Store.Values
                .Where(l => l.Latitude >= box.MinLatitude && l.Latitude <= box.MaxLatitude
                    && l.Longitude >= box.MinLongitude && l.Longitude <= box.MaxLongitude)
                .ToList();
            return Task.FromResult(found);
        }

        public Task<Location?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Store.GetValueOrDefault(id));

        public Task<(Location Location, IReadOnlyList<CrimeEvent> Events)?> GetWithEventsAsync(
            Guid id,
            CancellationToken cancellationToken)
        {
            if (!Store.TryGetValue(id, out var location))
            {
                return Task.FromResult<(Location, IReadOnlyList<CrimeEvent>)?>(null);
            }

            IReadOnlyList<CrimeEvent> events = _events.Store.Values.Where(e => e.LocationId == id).ToList();
            return Task.FromResult<(Location, IReadOnlyList<CrimeEvent>)?>((location, events));
        }

        public Task<bool> HasOtherEventsAsync(Guid locationId, Guid exceptEventId, CancellationToken cancellationToken) =>
            Task.FromResult(_events.Store.Values.Any(e => e.LocationId == locationId && e.Id != exceptEventId));

        public Task AddAsync(Location location, CancellationToken cancellationToken)
        {
            Store[location.Id] = location;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(Location location, CancellationToken cancellationToken)
        {
            Store.Remove(location.Id);
            return Task.CompletedTask;
        }
    }
}
