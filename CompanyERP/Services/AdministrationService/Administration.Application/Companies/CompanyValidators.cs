using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Organization;
using FluentValidation;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>
/// Every rule on what the form of a company sends. The commands derive from <see cref="CompanyInput"/>, so a failure is reported against the field
/// (<c>code</c>, <c>website</c>), which is the name of the form control.
/// </summary>
internal abstract class CompanyInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : CompanyInput
{
    protected CompanyInputValidator()
    {
        RuleFor(company => company.Code).CodeRule("company");
        RuleFor(company => company.Name).NameRule("company");
        RuleFor(company => company.LegalName).OptionalText("legal name", OrgText.MaxLegalName);
        RuleFor(company => company.RegistrationNumber).OptionalText("registration number", OrgText.MaxRegistrationNumber);
        RuleFor(company => company.TaxNumber).OptionalText("tax number", OrgText.MaxTaxNumber);
        RuleFor(company => company.Email).OptionalEmail();
        RuleFor(company => company.Phone).OptionalText("phone number", OrgText.MaxPhone);

        RuleFor(company => company.Website).Cascade(CascadeMode.Stop)
            .Must(value => OrgText.Clean(value) is not { } text || text.Length <= OrgText.MaxWebsite).WithMessage($"The website can have at most {OrgText.MaxWebsite} characters.")
            .Must(value => OrgText.Clean(value) is null || OrgText.IsWebsite(value)).WithMessage("Enter a website address that starts with http:// or https://.");

        RuleFor(company => company.AddressLine1).OptionalText("address line", OrgText.MaxAddressLine);
        RuleFor(company => company.AddressLine2).OptionalText("address line", OrgText.MaxAddressLine);
        RuleFor(company => company.City).OptionalText("city", OrgText.MaxCity);
        RuleFor(company => company.State).OptionalText("state", OrgText.MaxState);
        RuleFor(company => company.PostalCode).OptionalText("postal code", OrgText.MaxPostalCode);
        RuleFor(company => company.CountryCode).OptionalCountryCode();

        RuleFor(company => company.TimeZone)
            .Must(value => OrgText.Clean(value) is null || OrgText.IsTimeZone(value))
            .WithMessage("Choose a time zone this system knows, such as Asia/Dubai or Europe/London.");
    }
}

internal sealed class CreateCompanyCommandValidator : CompanyInputValidator<CreateCompanyCommand>;

internal sealed class UpdateCompanyCommandValidator : CompanyInputValidator<UpdateCompanyCommand>
{
    public UpdateCompanyCommandValidator() =>
        RuleFor(company => company.Version).NotNull().WithMessage("Send the version of the company you are changing.");
}

internal sealed class ListCompaniesQueryValidator : AbstractValidator<ListCompaniesQuery>
{
    public ListCompaniesQueryValidator() => RuleFor(query => query.Status).MustBeAStatus();
}
