using FluentValidation.TestHelper;
using ForensicGraph.Application.Persons;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Tests.Application;

public class PersonWriteDtoValidatorTests
{
    private static PersonWriteDto Valid() => new()
    {
        FirstName = "Anna",
        LastName = "Nováková",
        Citizenships = new[] { "CZ" },
        PassportNumbers = new[] { "P123" },
        Phones = new[] { "+420111222333" },
        PhysicalDescription = "Tall.",
    };

    [Fact]
    public void Valid_dto_passes()
    {
        var result = new PersonWriteDtoValidator().TestValidate(Valid());
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Empty_first_name_fails()
    {
        var result = new PersonWriteDtoValidator().TestValidate(Valid() with { FirstName = "" });
        result.ShouldHaveValidationErrorFor(x => x.FirstName);
    }

    [Fact]
    public void Empty_last_name_fails()
    {
        var result = new PersonWriteDtoValidator().TestValidate(Valid() with { LastName = "" });
        result.ShouldHaveValidationErrorFor(x => x.LastName);
    }

    [Fact]
    public void First_name_over_limit_fails()
    {
        var result = new PersonWriteDtoValidator().TestValidate(
            Valid() with { FirstName = new string('a', Person.NameMaxLength + 1) });
        result.ShouldHaveValidationErrorFor(x => x.FirstName);
    }

    [Fact]
    public void Phone_number_over_limit_fails()
    {
        var result = new PersonWriteDtoValidator().TestValidate(
            Valid() with { Phones = new[] { new string('9', Person.PhoneMaxLength + 1) } });
        result.ShouldHaveValidationErrorFor("Phones[0]");
    }

    [Fact]
    public void Too_many_phone_numbers_fail()
    {
        var phones = Enumerable.Range(0, Person.MaxPhones + 1).Select(i => $"+42060000000{i:D2}").ToArray();
        var result = new PersonWriteDtoValidator().TestValidate(Valid() with { Phones = phones });
        result.ShouldHaveValidationErrorFor(x => x.Phones);
    }

    [Fact]
    public void Too_many_passport_numbers_fail()
    {
        var passports = Enumerable.Range(0, Person.MaxPassports + 1).Select(i => $"P{i:D3}").ToArray();
        var result = new PersonWriteDtoValidator().TestValidate(Valid() with { PassportNumbers = passports });
        result.ShouldHaveValidationErrorFor(x => x.PassportNumbers);
    }

    [Fact]
    public void Physical_description_over_limit_fails()
    {
        var result = new PersonWriteDtoValidator().TestValidate(
            Valid() with { PhysicalDescription = new string('a', Person.PhysicalDescriptionMaxLength + 1) });
        result.ShouldHaveValidationErrorFor(x => x.PhysicalDescription);
    }

    [Fact]
    public void Citizenship_over_limit_fails()
    {
        var result = new PersonWriteDtoValidator().TestValidate(
            Valid() with { Citizenships = new[] { new string('a', Person.CitizenshipMaxLength + 1) } });
        result.ShouldHaveValidationErrorFor("Citizenships[0]");
    }

    [Fact]
    public void Passport_over_limit_fails()
    {
        var result = new PersonWriteDtoValidator().TestValidate(
            Valid() with { PassportNumbers = new[] { new string('a', Person.PassportMaxLength + 1) } });
        result.ShouldHaveValidationErrorFor("PassportNumbers[0]");
    }

    [Fact]
    public void Blank_citizenship_fails()
    {
        var result = new PersonWriteDtoValidator().TestValidate(
            Valid() with { Citizenships = new[] { "  " } });
        result.ShouldHaveValidationErrorFor("Citizenships[0]");
    }

    [Fact]
    public void Blank_passport_fails()
    {
        var result = new PersonWriteDtoValidator().TestValidate(
            Valid() with { PassportNumbers = new[] { "" } });
        result.ShouldHaveValidationErrorFor("PassportNumbers[0]");
    }
}
