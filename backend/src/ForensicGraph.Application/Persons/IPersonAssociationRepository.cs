using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Persons;

/// <summary>
/// Persistence for <see cref="PersonAssociation"/>. Shares the unit of work with the
/// other repositories, so <see cref="SaveChangesAsync"/> saves their changes too.
/// </summary>
public interface IPersonAssociationRepository
{
    /// <summary>All associations where the person is on either side of the pair (read-only).</summary>
    Task<IReadOnlyList<PersonAssociation>> ListForPersonAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>The association between two persons, in either order, tracked for changes.</summary>
    Task<PersonAssociation?> GetAsync(Guid personId, Guid otherPersonId, CancellationToken cancellationToken);

    Task AddAsync(PersonAssociation association, CancellationToken cancellationToken);

    Task RemoveAsync(PersonAssociation association, CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
