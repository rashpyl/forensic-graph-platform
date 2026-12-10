using FluentValidation.TestHelper;
using ForensicGraph.Application.Persons;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Application;

public class PersonAssociationWriteDtoValidatorTests
{
    private static readonly PersonAssociationWriteDtoValidator Validator = new();

    private static PersonAssociationWriteDto ValidDto() => new()
    {
        OtherPersonId = Guid.NewGuid(),
        Type = AssociationType.Friend,
        Confidence = 3,
        Note = "Neighbours.",
    };

    [Fact]
    public void Valid_dto_passes_and_other_person_may_be_omitted_on_update()
    {
        Validator.TestValidate(ValidDto()).ShouldNotHaveAnyValidationErrors();
        Validator.TestValidate(ValidDto() with { OtherPersonId = null }).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Empty_other_person_fails()
    {
        Validator.TestValidate(ValidDto() with { OtherPersonId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.OtherPersonId);
    }

    [Fact]
    public void Missing_or_unknown_type_fails()
    {
        Validator.TestValidate(ValidDto() with { Type = null }).ShouldHaveValidationErrorFor(x => x.Type);
        Validator.TestValidate(ValidDto() with { Type = (AssociationType)99 }).ShouldHaveValidationErrorFor(x => x.Type);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Confidence_outside_range_fails(int confidence)
    {
        Validator.TestValidate(ValidDto() with { Confidence = confidence })
            .ShouldHaveValidationErrorFor(x => x.Confidence);
    }

    [Fact]
    public void Too_long_note_fails()
    {
        Validator.TestValidate(ValidDto() with { Note = new string('x', PersonAssociation.NoteMaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Note);
    }
}
