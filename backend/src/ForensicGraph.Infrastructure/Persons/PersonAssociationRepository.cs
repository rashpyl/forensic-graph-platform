using ForensicGraph.Application.Persons;
using ForensicGraph.Domain.Persons;
using ForensicGraph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ForensicGraph.Infrastructure.Persons;

/// <summary>
/// EF Core-backed implementation of <see cref="IPersonAssociationRepository"/>.
/// Pairs are looked up in their stored order (<see cref="PersonAssociation.OrderPair"/>),
/// so the primary key index is used whichever order the caller passes.
/// </summary>
public sealed class PersonAssociationRepository : IPersonAssociationRepository
{
    private readonly ForensicGraphDbContext _db;

    public PersonAssociationRepository(ForensicGraphDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<PersonAssociation>> ListForPersonAsync(
        Guid personId,
        CancellationToken cancellationToken)
    {
        return await _db.PersonAssociations
            .AsNoTracking()
            .Where(a => a.PersonAId == personId || a.PersonBId == personId)
            .ToListAsync(cancellationToken);
    }

    public Task<PersonAssociation?> GetAsync(Guid personId, Guid otherPersonId, CancellationToken cancellationToken)
    {
        var (a, b) = PersonAssociation.OrderPair(personId, otherPersonId);
        return _db.PersonAssociations.FirstOrDefaultAsync(
            x => x.PersonAId == a && x.PersonBId == b, cancellationToken);
    }

    public async Task AddAsync(PersonAssociation association, CancellationToken cancellationToken)
    {
        await _db.PersonAssociations.AddAsync(association, cancellationToken);
    }

    public Task RemoveAsync(PersonAssociation association, CancellationToken cancellationToken)
    {
        _db.PersonAssociations.Remove(association);
        return Task.CompletedTask;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        return _db.SaveChangesWithConflictDetectionAsync(cancellationToken);
    }
}
