using FluentValidation;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Persons;

/// <summary>
/// Validates that a <see cref="PersonAssociationWriteDto"/> matches the invariants
/// enforced by <see cref="PersonAssociation"/>. Rules that need the route (a person
/// associated with themselves, a missing other person on create) are checked by
/// <see cref="PersonAssociationService"/>.
/// </summary>
public sealed class PersonAssociationWriteDtoValidator : AbstractValidator<PersonAssociationWriteDto>
{
    public PersonAssociationWriteDtoValidator()
    {
        RuleFor(x => x.OtherPersonId)
            .NotEqual(Guid.Empty)
            .When(x => x.OtherPersonId is not null)
            .WithMessage("The other person must be specified.");

        RuleFor(x => x.Type)
            .NotNull()
            .WithMessage("Association type must be provided.")
            .IsInEnum()
            .WithMessage("Unknown association type.");

        RuleFor(x => x.Confidence)
            .InclusiveBetween(PersonAssociation.MinConfidence, PersonAssociation.MaxConfidence)
            .WithMessage(
                $"Confidence must be between {PersonAssociation.MinConfidence} and {PersonAssociation.MaxConfidence}.");

        RuleFor(x => x.Note)
            .MaximumLength(PersonAssociation.NoteMaxLength)
            .WithMessage($"Note must be at most {PersonAssociation.NoteMaxLength} characters.");
    }
}
