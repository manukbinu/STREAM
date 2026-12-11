using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using FluentValidation;

namespace CompanyERP.Administration.Application.Operations;

internal abstract class CustomerInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : CustomerInput
{
    private const int MaxContacts = 100;
    private const int MaxTerms = 50;
    private const int MaxDocuments = 100;

    protected CustomerInputValidator()
    {
        RuleFor(customer => customer.Code).Cascade(CascadeMode.Stop)
            .Must(code => OrgText.CleanRequired(code).Length > 0).WithMessage("Enter the customer ID.")
            .Must(OrgText.IsCode).WithMessage("The customer ID is 1 to 30 letters, digits, hyphens or underscores, with no spaces.");

        RuleFor(customer => customer.Name).Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the customer name.")
            .Must(name => OrgText.CleanRequired(name).Length <= Customer.MaxName).WithMessage($"The name can have at most {Customer.MaxName} characters.");

        When(customer => !customer.IsActive, () =>
            RuleFor(customer => customer.InactiveReason).Cascade(CascadeMode.Stop)
                .Must(reason => OrgText.CleanRequired(reason).Length > 0).WithMessage("Say why the customer is not active.")
                .Must(reason => OrgText.CleanRequired(reason).Length <= Customer.MaxReason).WithMessage($"The reason can have at most {Customer.MaxReason} characters."));

        RuleFor(customer => customer.CountryCode)
            .Must(value => OrgText.Clean(value) is null || OrgText.IsCountryCode(value))
            .WithMessage("Choose a country.");

        Short(customer => customer.TaxNumber, Customer.MaxTaxNumber, "TRN number");
        Short(customer => customer.AccountNumber, Customer.MaxAccountNumber, "account number");
        Short(customer => customer.Phone, Customer.MaxPhone, "telephone number");
        Short(customer => customer.Mobile, Customer.MaxPhone, "mobile number");
        Short(customer => customer.Fax, Customer.MaxPhone, "fax number");
        Short(customer => customer.Website, Customer.MaxWebsite, "website");
        Short(customer => customer.PoBox, Customer.MaxPoBox, "P.O. Box");
        Short(customer => customer.Address, Customer.MaxAddress, "address");

        RuleFor(customer => customer.Email)
            .Must(value => OrgText.Clean(value) is null || OrgText.IsEmail(value))
            .WithMessage("Enter a valid email address.");

        RuleFor(customer => customer.TermIds)
            .Must(terms => terms is null || terms.Count <= MaxTerms)
            .WithMessage($"A customer can have at most {MaxTerms} sets of terms.");

        RuleFor(customer => customer.Contacts)
            .Must(contacts => contacts is null || contacts.Count <= MaxContacts)
            .WithMessage($"A customer can have at most {MaxContacts} contacts.");
        RuleForEach(customer => customer.Contacts).ChildRules(contact =>
        {
            contact.RuleFor(row => row.Name).Cascade(CascadeMode.Stop)
                .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the contact's name.")
                .Must(name => OrgText.CleanRequired(name).Length <= CustomerContact.MaxName).WithMessage($"The name can have at most {CustomerContact.MaxName} characters.");
            contact.RuleFor(row => row.Number)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= CustomerContact.MaxNumber)
                .WithMessage($"The number can have at most {CustomerContact.MaxNumber} characters.");
            contact.RuleFor(row => row.Designation)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= CustomerContact.MaxDesignation)
                .WithMessage($"The designation can have at most {CustomerContact.MaxDesignation} characters.");
            contact.RuleFor(row => row.Email)
                .Must(value => OrgText.Clean(value) is null || OrgText.IsEmail(value))
                .WithMessage("Enter a valid email address.");
        });

        RuleFor(customer => customer.Documents)
            .Must(documents => documents is null || documents.Count <= MaxDocuments)
            .WithMessage($"A customer can have at most {MaxDocuments} documents.");
        RuleForEach(customer => customer.Documents).ChildRules(document =>
        {
            document.RuleFor(row => row.DocumentTypeId).NotNull().WithMessage("Choose the document type.");
            document.RuleFor(row => row.FileId).NotNull().WithMessage("Attach the document.");
            document.RuleFor(row => row.Remarks)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= CustomerDocument.MaxRemarks)
                .WithMessage($"The remarks can have at most {CustomerDocument.MaxRemarks} characters.");
        });
    }

    private void Short(System.Linq.Expressions.Expression<Func<TCommand, string?>> field, int max, string what) =>
        RuleFor(field)
            .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= max)
            .WithMessage($"The {what} can have at most {max} characters.");
}

internal sealed class CreateCustomerCommandValidator : CustomerInputValidator<CreateCustomerCommand>;

internal sealed class UpdateCustomerCommandValidator : CustomerInputValidator<UpdateCustomerCommand>
{
    public UpdateCustomerCommandValidator() =>
        RuleFor(customer => customer.Version).NotNull().WithMessage("Send the version of the customer you are changing.");
}

internal sealed class DeactivateCustomerCommandValidator : AbstractValidator<DeactivateCustomerCommand>
{
    public DeactivateCustomerCommandValidator() =>
        RuleFor(command => command.Reason).Cascade(CascadeMode.Stop)
            .Must(reason => OrgText.CleanRequired(reason).Length > 0).WithMessage("Say why the customer is not active.")
            .Must(reason => OrgText.CleanRequired(reason).Length <= Customer.MaxReason).WithMessage($"The reason can have at most {Customer.MaxReason} characters.");
}
