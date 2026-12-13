using ForensicGraph.Application.Common;
using ForensicGraph.Application.Persons;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Application;

public class PersonAssociationServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);

    private static PersonAssociationWriteDto Write(Guid? otherPersonId = null) => new()
    {
        OtherPersonId = otherPersonId,
        Type = AssociationType.Accomplice,
        Confidence = 3,
        Note = "Seen together twice.",
    };

    [Fact]
    public async Task CreateAsync_returns_the_other_person_with_name()
    {
        var (service, _, anna, petr) = Build();

        var dto = await service.CreateAsync(anna.Id, Write(petr.Id), CancellationToken.None);

        Assert.Equal(petr.Id, dto.OtherPersonId);
        Assert.Equal("Petr Svoboda", dto.OtherPersonName);
        Assert.Equal(AssociationType.Accomplice, dto.Type);
        Assert.Equal(Now, dto.CreatedAt);
    }

    [Fact]
    public async Task Association_is_listed_for_both_persons()
    {
        var (service, _, anna, petr) = Build();
        await service.CreateAsync(anna.Id, Write(petr.Id), CancellationToken.None);

        var forAnna = await service.ListAsync(anna.Id, CancellationToken.None);
        var forPetr = await service.ListAsync(petr.Id, CancellationToken.None);

        Assert.Equal(petr.Id, Assert.Single(forAnna).OtherPersonId);
        Assert.Equal("Anna Nováková", Assert.Single(forPetr).OtherPersonName);
    }

    [Fact]
    public async Task CreateAsync_with_self_throws_Conflict()
    {
        var (service, _, anna, _) = Build();

        await Assert.ThrowsAsync<ConflictException>(
            () => service.CreateAsync(anna.Id, Write(anna.Id), CancellationToken.None));
    }

    [Fact]
    public async Task CreateAsync_for_existing_pair_in_either_order_throws_Conflict()
    {
        var (service, repo, anna, petr) = Build();
        await service.CreateAsync(anna.Id, Write(petr.Id), CancellationToken.None);

        await Assert.ThrowsAsync<ConflictException>(
            () => service.CreateAsync(anna.Id, Write(petr.Id), CancellationToken.None));
        await Assert.ThrowsAsync<ConflictException>(
            () => service.CreateAsync(petr.Id, Write(anna.Id), CancellationToken.None));
        Assert.Single(repo.Store);
    }

    [Fact]
    public async Task CreateAsync_with_unknown_person_throws_NotFound()
    {
        var (service, _, anna, _) = Build();

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.CreateAsync(anna.Id, Write(Guid.NewGuid()), CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(
            () => service.CreateAsync(Guid.NewGuid(), Write(anna.Id), CancellationToken.None));
    }

    [Fact]
    public async Task CreateAsync_without_other_person_throws_ValidationFailed()
    {
        var (service, _, anna, _) = Build();

        await Assert.ThrowsAsync<ValidationFailedException>(
            () => service.CreateAsync(anna.Id, Write(), CancellationToken.None));
    }

    [Fact]
    public async Task UpdateAsync_changes_details_but_keeps_the_pair()
    {
        var (service, repo, anna, petr) = Build();
        await service.CreateAsync(anna.Id, Write(petr.Id), CancellationToken.None);
        var stored = Assert.Single(repo.Store);
        var (a, b) = (stored.PersonAId, stored.PersonBId);

        var updated = await service.UpdateAsync(
            petr.Id,
            anna.Id,
            Write() with { Type = AssociationType.Family, Confidence = 5, Note = null },
            CancellationToken.None);

        Assert.Equal(anna.Id, updated.OtherPersonId);
        Assert.Equal(AssociationType.Family, updated.Type);
        Assert.Equal(5, updated.Confidence);
        Assert.Null(updated.Note);
        Assert.Equal((a, b), (stored.PersonAId, stored.PersonBId));
    }

    [Fact]
    public async Task UpdateAsync_with_a_different_other_person_is_rejected()
    {
        var (service, repo, anna, petr) = Build();
        await service.CreateAsync(anna.Id, Write(petr.Id), CancellationToken.None);

        await Assert.ThrowsAsync<ValidationFailedException>(() => service.UpdateAsync(
            anna.Id, petr.Id, Write(Guid.NewGuid()), CancellationToken.None));
        Assert.Equal(AssociationType.Accomplice, Assert.Single(repo.Store).Type);
    }

    [Fact]
    public async Task UpdateAsync_with_stale_version_throws_Conflict()
    {
        var (service, _, anna, petr) = Build();
        var created = await service.CreateAsync(anna.Id, Write(petr.Id), CancellationToken.None);

        await Assert.ThrowsAsync<ConflictException>(() => service.UpdateAsync(
            anna.Id, petr.Id, Write() with { Version = created.Version + 1 }, CancellationToken.None));
    }

    [Fact]
    public async Task UpdateAsync_and_DeleteAsync_for_missing_pair_throw_NotFound()
    {
        var (service, _, anna, petr) = Build();

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.UpdateAsync(anna.Id, petr.Id, Write(), CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(
            () => service.DeleteAsync(anna.Id, petr.Id, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteAsync_works_from_either_side()
    {
        var (service, repo, anna, petr) = Build();
        await service.CreateAsync(anna.Id, Write(petr.Id), CancellationToken.None);

        await service.DeleteAsync(petr.Id, anna.Id, CancellationToken.None);

        Assert.Empty(repo.Store);
    }

    [Fact]
    public async Task ListAsync_for_unknown_person_throws_NotFound()
    {
        var (service, _, _, _) = Build();

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.ListAsync(Guid.NewGuid(), CancellationToken.None));
    }

    private static (PersonAssociationService Service, StubAssociationRepository Repo, Person Anna, Person Petr) Build()
    {
        var persons = new StubPersonRepository();
        var anna = persons.Add("Anna", "Nováková");
        var petr = persons.Add("Petr", "Svoboda");
        var repo = new StubAssociationRepository();
        var service = new PersonAssociationService(repo, persons, new FixedTimeProvider(Now));
        return (service, repo, anna, petr);
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }

    private sealed class StubAssociationRepository : IPersonAssociationRepository
    {
        public List<PersonAssociation> Store { get; } = new();

        public Task<IReadOnlyList<PersonAssociation>> ListForPersonAsync(Guid personId, CancellationToken cancellationToken)
        {
            IReadOnlyList<PersonAssociation> result =
                Store.Where(a => a.PersonAId == personId || a.PersonBId == personId).ToList();
            return Task.FromResult(result);
        }

        public Task<PersonAssociation?> GetAsync(Guid personId, Guid otherPersonId, CancellationToken cancellationToken)
        {
            var (a, b) = PersonAssociation.OrderPair(personId, otherPersonId);
            return Task.FromResult(Store.FirstOrDefault(x => x.PersonAId == a && x.PersonBId == b));
        }

        public Task AddAsync(PersonAssociation association, CancellationToken cancellationToken)
        {
            Store.Add(association);
            return Task.CompletedTask;
        }

        public Task RemoveAsync(PersonAssociation association, CancellationToken cancellationToken)
        {
            Store.Remove(association);
            return Task.CompletedTask;
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(1);
    }

    private sealed class StubPersonRepository : IPersonRepository
    {
        private readonly Dictionary<Guid, Person> _store = new();

        public Person Add(string firstName, string lastName)
        {
            var person = Person.Create(
                Guid.NewGuid(), firstName, lastName, Array.Empty<string>(), Array.Empty<string>(),
                Array.Empty<string>(), null, Now);
            _store[person.Id] = person;
            return person;
        }

        public Task<Person?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_store.GetValueOrDefault(id));

        public Task<IReadOnlyList<Person>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
        {
            IReadOnlyList<Person> result = ids.Distinct().Where(_store.ContainsKey).Select(id => _store[id]).ToList();
            return Task.FromResult(result);
        }

        public Task<(IReadOnlyList<PersonListRow> Items, int TotalCount)> ListAsync(
            PersonListQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AddAsync(Person entity, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task UpdateAsync(Person entity, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RemoveAsync(Person entity, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(1);
    }
}
