using ForensicGraph.Application.Common;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Persons;

/// <summary>
/// Use cases for <see cref="PersonAssociation"/>, the undirected person-to-person edge:
/// list the associations of a person, create, update and delete one. The pair is
/// addressed by the two person ids in any order; the stored order is the domain's concern.
/// Only the type, confidence and note of an existing association can be changed.
/// </summary>
public sealed class PersonAssociationService
{
    private readonly IPersonAssociationRepository _repository;
    private readonly IPersonRepository _personRepository;
    private readonly TimeProvider _timeProvider;

    public PersonAssociationService(
        IPersonAssociationRepository repository,
        IPersonRepository personRepository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _personRepository = personRepository;
        _timeProvider = timeProvider;
    }

    /// <summary>Associations of a person, strongest first, then by the other person's name.</summary>
    public async Task<IReadOnlyList<PersonAssociationDto>> ListAsync(Guid personId, CancellationToken cancellationToken)
    {
        _ = await _personRepository.GetByIdAsync(personId, cancellationToken)
            ?? throw new NotFoundException(nameof(Person), personId);

        var associations = await _repository.ListForPersonAsync(personId, cancellationToken);
        if (associations.Count == 0)
        {
            return Array.Empty<PersonAssociationDto>();
        }

        var others = await _personRepository.GetManyAsync(
            associations.Select(a => a.OtherThan(personId)), cancellationToken);
        var lookup = others.ToDictionary(p => p.Id);

        return associations
            .Select(a => ToDto(a, personId, lookup.GetValueOrDefault(a.OtherThan(personId))))
            .OrderByDescending(d => d.Confidence)
            .ThenBy(d => d.OtherPersonName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<PersonAssociationDto> CreateAsync(
        Guid personId,
        PersonAssociationWriteDto dto,
        CancellationToken cancellationToken)
    {
        var otherPersonId = dto.OtherPersonId
            ?? throw new ValidationFailedException(new[] { "The other person must be specified." });

        if (personId == otherPersonId)
        {
            throw new ConflictException("A person cannot be associated with themselves.");
        }

        _ = await _personRepository.GetByIdAsync(personId, cancellationToken)
            ?? throw new NotFoundException(nameof(Person), personId);
        var other = await _personRepository.GetByIdAsync(otherPersonId, cancellationToken)
            ?? throw new NotFoundException(nameof(Person), otherPersonId);

        if (await _repository.GetAsync(personId, otherPersonId, cancellationToken) is not null)
        {
            throw new ConflictException("These persons are already associated.");
        }

        var association = PersonAssociation.Create(
            personId,
            otherPersonId,
            RequiredType(dto),
            dto.Confidence,
            dto.Note,
            _timeProvider.GetUtcNow().UtcDateTime);

        await _repository.AddAsync(association, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
        return ToDto(association, personId, other);
    }

    public async Task<PersonAssociationDto> UpdateAsync(
        Guid personId,
        Guid otherPersonId,
        PersonAssociationWriteDto dto,
        CancellationToken cancellationToken)
    {
        if (dto.OtherPersonId is { } sent && sent != otherPersonId)
        {
            throw new ValidationFailedException(new[]
            {
                "The persons of an association cannot be changed. Delete it and create a new one.",
            });
        }

        var association = await GetExistingAsync(personId, otherPersonId, cancellationToken);

        if (dto.Version is { } expected && expected != association.Version)
        {
            throw new ConflictException(
                "This association was changed by someone else after you opened it. Reload it and apply your changes again.");
        }

        association.Update(RequiredType(dto), dto.Confidence, dto.Note, _timeProvider.GetUtcNow().UtcDateTime);
        await _repository.SaveChangesAsync(cancellationToken);

        var other = await _personRepository.GetByIdAsync(otherPersonId, cancellationToken);
        return ToDto(association, personId, other);
    }

    public async Task DeleteAsync(Guid personId, Guid otherPersonId, CancellationToken cancellationToken)
    {
        var association = await GetExistingAsync(personId, otherPersonId, cancellationToken);
        await _repository.RemoveAsync(association, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
    }

    private async Task<PersonAssociation> GetExistingAsync(
        Guid personId,
        Guid otherPersonId,
        CancellationToken cancellationToken)
    {
        return await _repository.GetAsync(personId, otherPersonId, cancellationToken)
            ?? throw new NotFoundException(
                $"No association between persons '{personId}' and '{otherPersonId}' was found.");
    }

    // The validator rejects a missing type before the request reaches the service.
    private static AssociationType RequiredType(PersonAssociationWriteDto dto) =>
        dto.Type ?? throw new ArgumentException("Type must be provided.", nameof(dto));

    private static PersonAssociationDto ToDto(PersonAssociation association, Guid personId, Person? other) => new()
    {
        OtherPersonId = association.OtherThan(personId),
        OtherPersonName = other is null ? string.Empty : $"{other.FirstName} {other.LastName}",
        Type = association.Type,
        Confidence = association.Confidence,
        Note = association.Note,
        CreatedAt = association.CreatedAt,
        UpdatedAt = association.UpdatedAt,
        Version = association.Version,
    };
}
