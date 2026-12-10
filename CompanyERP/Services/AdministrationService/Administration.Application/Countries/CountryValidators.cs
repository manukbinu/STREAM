using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Countries;
using CompanyERP.Administration.Domain.Organization;
using FluentValidation;

namespace CompanyERP.Administration.Application.Countries;

internal abstract class CountryInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : CountryInput
{
    protected CountryInputValidator()
    {
        RuleFor(country => country.Code).Must(OrgText.IsCountryCode).WithMessage("The country code is two letters, such as AE or GB.");

        RuleFor(country => country.Name).Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the country name.")
            .Must(name => OrgText.CleanRequired(name).Length <= Country.MaxName).WithMessage($"The name can have at most {Country.MaxName} characters.");

        RuleFor(country => country.Alpha3Code)
            .Must(value => OrgText.Clean(value) is not { } text || IsThreeLetters(text))
            .WithMessage("The three-letter code is three letters, such as ARE or GBR.");

        RuleFor(country => country.DialingCode)
            .Must(value => OrgText.Clean(value) is not { } text || IsDialingCode(text))
            .WithMessage("The dialing code is a + and digits, such as +971.");

        RuleFor(country => country.CurrencyCode)
            .Must(value => OrgText.Clean(value) is not { } text || IsThreeLetters(text))
            .WithMessage("The currency code is three letters, such as AED or GBP.");
    }

    private static bool IsThreeLetters(string text) => text.Length == Country.Alpha3Length && text.All(char.IsAsciiLetter);

    private static bool IsDialingCode(string text) =>
        text.Length is > 1 and <= Country.MaxDialingCode && text[0] == '+' && char.IsAsciiDigit(text[1])
        && text[1..].All(character => char.IsAsciiDigit(character) || character is '-' or ' ');
}

internal sealed class CreateCountryCommandValidator : CountryInputValidator<CreateCountryCommand>;

internal sealed class UpdateCountryCommandValidator : CountryInputValidator<UpdateCountryCommand>
{
    public UpdateCountryCommandValidator() =>
        RuleFor(country => country.Version).NotNull().WithMessage("Send the version of the country you are changing.");
}

internal sealed class ListCountriesQueryValidator : AbstractValidator<ListCountriesQuery>
{
    public ListCountriesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
