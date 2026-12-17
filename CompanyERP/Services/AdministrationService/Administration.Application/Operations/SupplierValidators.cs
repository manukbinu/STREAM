using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using FluentValidation;

namespace CompanyERP.Administration.Application.Operations;

internal abstract class SupplierInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : SupplierInput
{
    private const int MaxBankAccounts = 20;
    private const int MaxContacts = 100;
    private const int MaxTerms = 50;
    private const int MaxDocuments = 100;

    protected SupplierInputValidator()
    {
        RuleFor(supplier => supplier.Code).Cascade(CascadeMode.Stop)
            .Must(code => OrgText.CleanRequired(code).Length > 0).WithMessage("Enter the supplier ID.")
            .Must(OrgText.IsCode).WithMessage("The supplier ID is 1 to 30 letters, digits, hyphens or underscores, with no spaces.");

        RuleFor(supplier => supplier.Name).Cascade(CascadeMode.Stop)
            .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the supplier name.")
            .Must(name => OrgText.CleanRequired(name).Length <= Supplier.MaxName).WithMessage($"The name can have at most {Supplier.MaxName} characters.");

        RuleFor(supplier => supplier.ActiveFrom).NotNull().WithMessage("Choose the date the supplier is active from.");

        When(supplier => !supplier.IsActive, () =>
            RuleFor(supplier => supplier.InactiveReason).Cascade(CascadeMode.Stop)
                .Must(reason => OrgText.CleanRequired(reason).Length > 0).WithMessage("Say why the supplier is not active.")
                .Must(reason => OrgText.CleanRequired(reason).Length <= Supplier.MaxReason).WithMessage($"The reason can have at most {Supplier.MaxReason} characters."));

        RuleFor(supplier => supplier.CountryCode)
            .Must(value => OrgText.Clean(value) is null || OrgText.IsCountryCode(value))
            .WithMessage("Choose a country.");

        Short(supplier => supplier.TaxNumber, Supplier.MaxTaxNumber, "TRN number");
        Short(supplier => supplier.TradeLicenceNumber, Supplier.MaxTradeLicenceNumber, "trade licence number");
        Short(supplier => supplier.Location, Supplier.MaxLocation, "location");
        Short(supplier => supplier.PoBox, Supplier.MaxPoBox, "P.O. Box");
        Short(supplier => supplier.Mobile, Supplier.MaxPhone, "mobile number");
        Short(supplier => supplier.Phone, Supplier.MaxPhone, "phone number");
        Short(supplier => supplier.Website, Supplier.MaxWebsite, "website");
        Short(supplier => supplier.Fax, Supplier.MaxPhone, "fax number");
        Short(supplier => supplier.Address, Supplier.MaxAddress, "address");

        RuleFor(supplier => supplier.Email)
            .Must(value => OrgText.Clean(value) is null || OrgText.IsEmail(value))
            .WithMessage("Enter a valid email address.");

        RuleFor(supplier => supplier.BankAccounts)
            .Must(accounts => accounts is null || accounts.Count <= MaxBankAccounts)
            .WithMessage($"A supplier can have at most {MaxBankAccounts} bank accounts.");
        RuleForEach(supplier => supplier.BankAccounts).ChildRules(account =>
        {
            account.RuleFor(row => row.AccountName).Cascade(CascadeMode.Stop)
                .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the account name.")
                .Must(name => OrgText.CleanRequired(name).Length <= SupplierBankAccount.MaxAccountName).WithMessage($"The account name can have at most {SupplierBankAccount.MaxAccountName} characters.");
            account.RuleFor(row => row.BankName).Cascade(CascadeMode.Stop)
                .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the bank name.")
                .Must(name => OrgText.CleanRequired(name).Length <= SupplierBankAccount.MaxBankName).WithMessage($"The bank name can have at most {SupplierBankAccount.MaxBankName} characters.");
            account.RuleFor(row => row.AccountNumber).Cascade(CascadeMode.Stop)
                .Must((row, number) => OrgText.Clean(number) is not null || OrgText.Clean(row.Iban) is not null).WithMessage("Enter the account number or the IBAN.")
                .Must(number => (OrgText.Clean(number)?.Length ?? 0) <= SupplierBankAccount.MaxAccountNumber).WithMessage($"The account number can have at most {SupplierBankAccount.MaxAccountNumber} characters.");
            account.RuleFor(row => row.Iban)
                .Must(value => (IbanFormat.Normalize(value)?.Length ?? 0) <= IbanFormat.MaxLength)
                .WithMessage($"An IBAN has at most {IbanFormat.MaxLength} letters and digits.");
            account.RuleFor(row => row.SwiftCode)
                .Must(value => (SwiftFormat.Normalize(value)?.Length ?? 0) <= SwiftFormat.MaxLength)
                .WithMessage("A SWIFT code is 8 or 11 letters and digits.");
            account.RuleFor(row => row.BankBranch)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierBankAccount.MaxBankBranch)
                .WithMessage($"The bank branch can have at most {SupplierBankAccount.MaxBankBranch} characters.");
            account.RuleFor(row => row.CurrencyCode)
                .Must(value => OrgText.Clean(value) is not { } code || (code.Length == SupplierBankAccount.CurrencyCodeLength && code.All(char.IsAsciiLetter)))
                .WithMessage("A currency is three letters, such as AED.");
            account.RuleFor(row => row.CountryCode)
                .Must(value => OrgText.Clean(value) is null || OrgText.IsCountryCode(value))
                .WithMessage("Choose a country.");
            account.RuleFor(row => row.BankAddress)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierBankAccount.MaxBankAddress)
                .WithMessage($"The bank address can have at most {SupplierBankAccount.MaxBankAddress} characters.");
        });

        RuleFor(supplier => supplier.TermIds)
            .Must(terms => terms is null || terms.Count <= MaxTerms)
            .WithMessage($"A supplier can have at most {MaxTerms} sets of terms.");

        RuleFor(supplier => supplier.ManufacturerIds)
            .Must(ids => ids is null || ids.Count <= SupplyLimits.MaxManufacturersPerSupplier)
            .WithMessage($"A supplier can deal in at most {SupplyLimits.MaxManufacturersPerSupplier} manufacturers.");

        RuleFor(supplier => supplier.Aliases)
            .Must(aliases => aliases is null || aliases.Count <= ProcurementText.MaxAliases)
            .WithMessage($"A manufacturer can have at most {ProcurementText.MaxAliases} other names.");
        RuleForEach(supplier => supplier.Aliases)
            .Must(alias => ProcurementText.TidyRequired(alias).Length <= ProcurementText.MaxAlias)
            .WithMessage($"A name can have at most {ProcurementText.MaxAlias} characters.");

        RuleFor(supplier => supplier.ProductGroupIds)
            .Must(ids => ids is null || ids.Count <= SupplyLimits.MaxProductGroupsPerSupplier)
            .WithMessage($"A supplier can deal in at most {SupplyLimits.MaxProductGroupsPerSupplier} product groups.");

        RuleFor(supplier => supplier.ItemIds)
            .Must(ids => ids is null || ids.Count <= SupplyLimits.MaxItemsPerSupplier)
            .WithMessage($"A supplier can be named for at most {SupplyLimits.MaxItemsPerSupplier} items.");

        RuleFor(supplier => supplier.Contacts)
            .Must(contacts => contacts is null || contacts.Count <= MaxContacts)
            .WithMessage($"A supplier can have at most {MaxContacts} contacts.");
        RuleForEach(supplier => supplier.Contacts).ChildRules(contact =>
        {
            contact.RuleFor(row => row.Name).Cascade(CascadeMode.Stop)
                .Must(name => OrgText.CleanRequired(name).Length > 0).WithMessage("Enter the contact's name.")
                .Must(name => OrgText.CleanRequired(name).Length <= SupplierContact.MaxName).WithMessage($"The name can have at most {SupplierContact.MaxName} characters.");
            contact.RuleFor(row => row.Number)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierContact.MaxNumber)
                .WithMessage($"The number can have at most {SupplierContact.MaxNumber} characters.");
            contact.RuleFor(row => row.Designation)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierContact.MaxDesignation)
                .WithMessage($"The designation can have at most {SupplierContact.MaxDesignation} characters.");
            contact.RuleFor(row => row.Email)
                .Must(value => OrgText.Clean(value) is null || OrgText.IsEmail(value))
                .WithMessage("Enter a valid email address.");
        });

        RuleFor(supplier => supplier.Documents)
            .Must(documents => documents is null || documents.Count <= MaxDocuments)
            .WithMessage($"A supplier can have at most {MaxDocuments} documents.");
        RuleForEach(supplier => supplier.Documents).ChildRules(document =>
        {
            document.RuleFor(row => row.DocumentTypeId).NotNull().WithMessage("Choose the document type.");
            document.RuleFor(row => row.FileId).NotNull().WithMessage("Attach the document.");
            document.RuleFor(row => row.Remarks)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierDocument.MaxRemarks)
                .WithMessage($"The remarks can have at most {SupplierDocument.MaxRemarks} characters.");
        });
    }

    private void Short(System.Linq.Expressions.Expression<Func<TCommand, string?>> field, int max, string what) =>
        RuleFor(field)
            .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= max)
            .WithMessage($"The {what} can have at most {max} characters.");
}

internal sealed class CreateSupplierCommandValidator : SupplierInputValidator<CreateSupplierCommand>;

internal sealed class UpdateSupplierCommandValidator : SupplierInputValidator<UpdateSupplierCommand>
{
    public UpdateSupplierCommandValidator() =>
        RuleFor(supplier => supplier.Version).NotNull().WithMessage("Send the version of the supplier you are changing.");
}

internal sealed class DeactivateSupplierCommandValidator : AbstractValidator<DeactivateSupplierCommand>
{
    public DeactivateSupplierCommandValidator() =>
        RuleFor(command => command.Reason).Cascade(CascadeMode.Stop)
            .Must(reason => OrgText.CleanRequired(reason).Length > 0).WithMessage("Say why the supplier is not active.")
            .Must(reason => OrgText.CleanRequired(reason).Length <= Supplier.MaxReason).WithMessage($"The reason can have at most {Supplier.MaxReason} characters.");
}
