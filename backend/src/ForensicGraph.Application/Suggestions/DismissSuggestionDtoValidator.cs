using FluentValidation;
using ForensicGraph.Domain.Persons;

namespace ForensicGraph.Application.Suggestions;

/// <summary>Checks the length of the optional reason, as <see cref="DismissedSuggestion"/> does.</summary>
public sealed class DismissSuggestionDtoValidator : AbstractValidator<DismissSuggestionDto>
{
    public DismissSuggestionDtoValidator()
    {
        RuleFor(x => x.Reason)
            .MaximumLength(DismissedSuggestion.ReasonMaxLength)
            .WithMessage($"Reason must be at most {DismissedSuggestion.ReasonMaxLength} characters.");
    }
}
