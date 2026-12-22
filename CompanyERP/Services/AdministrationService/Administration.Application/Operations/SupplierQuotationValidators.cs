using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using FluentValidation;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>What a person puts in about one version, whether the quotation is new or there already. Its errors name the fields of the form, without the "input" they travel in.</summary>
internal abstract class QuotationAnswersValidator<TCommand> : AbstractValidator<TCommand>
{
    private static readonly DateOnly FirstDay = new(2000, 1, 1);
    private static readonly DateOnly LastDay = new(2999, 12, 31);

    /// <param name="answers">Where the answers are in the command.</param>
    /// <param name="itemOf">What names an item: the RFQ's line in a new quotation, its number in one that is there.</param>
    protected QuotationAnswersValidator(Func<TCommand, QuotationAnswersInput> answers, Func<QuotationAnswerInput, long?> itemOf)
    {
        RuleFor(command => answers(command).SupplierReference)
            .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierQuotationRevision.MaxSupplierReference)
            .WithMessage($"The supplier's quotation number can have at most {SupplierQuotationRevision.MaxSupplierReference} characters.")
            .OverridePropertyName("supplierReference");
        RuleFor(command => answers(command).ValidUntil)
            .Must(day => day is null || (day >= FirstDay && day <= LastDay))
            .WithMessage("Enter a day that can be right.")
            .OverridePropertyName("validUntil");
        RuleFor(command => answers(command).Remarks)
            .Must(value => (value?.Trim().Length ?? 0) <= SupplierQuotationRevision.MaxRemarks)
            .WithMessage($"The remarks can have at most {SupplierQuotationRevision.MaxRemarks} characters.")
            .OverridePropertyName("remarks");

        RuleFor(command => answers(command).Lines).Cascade(CascadeMode.Stop)
            .Must(lines => lines is null || lines.Count <= SupplierQuotationLine.MaxLines)
            .WithMessage($"A quotation can have at most {SupplierQuotationLine.MaxLines} items.")
            .Must(lines => lines is null || lines.Select(itemOf).Distinct().Count() == lines.Count)
            .WithMessage("An item can be answered once.")
            .OverridePropertyName("lines");
        RuleForEach(command => answers(command).Lines).ChildRules(line =>
        {
            line.RuleFor(row => row.UnitPrice).Cascade(CascadeMode.Stop)
                .Must(price => price is null or >= 0).WithMessage("A price is zero or more.")
                .Must(price => price is null or <= SupplierQuotationLine.MaxUnitPrice).WithMessage("The price is too large.")
                .Must(price => price is not { } value || decimal.Round(value, 4) == value).WithMessage("A price can have at most four decimal places.");
            line.RuleFor(row => row.Currency)
                .Must(value => string.IsNullOrWhiteSpace(value) || Currencies.IsOne(value))
                .WithMessage("A currency is three letters, such as USD.");
            line.RuleFor(row => row.DeliveryDays)
                .Must(days => days is null or (>= 0 and <= SupplierQuotationLine.MaxDeliveryDays))
                .WithMessage($"The delivery time is from 0 to {SupplierQuotationLine.MaxDeliveryDays} days.");
            line.RuleFor(row => row.CountryOfOrigin)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierQuotationLine.MaxCountryOfOrigin)
                .WithMessage($"The country of origin can have at most {SupplierQuotationLine.MaxCountryOfOrigin} characters.");
            line.RuleFor(row => row.OfferedManufacturer)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierQuotationLine.MaxManufacturerName)
                .WithMessage($"The manufacturer can have at most {SupplierQuotationLine.MaxManufacturerName} characters.");
            line.RuleFor(row => row.OfferedPartNumber)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierQuotationLine.MaxPartNumber)
                .WithMessage($"The part number can have at most {SupplierQuotationLine.MaxPartNumber} characters.");
            line.RuleFor(row => row.Remarks)
                .Must(value => (value?.Trim().Length ?? 0) <= SupplierQuotationLine.MaxRemarks)
                .WithMessage($"The remarks can have at most {SupplierQuotationLine.MaxRemarks} characters.");
        }).OverridePropertyName("lines");

        RuleFor(command => answers(command).FileIds)
            .Must(files => files is null || files.Count <= SupplierQuotationFile.MaxFilesOfAPerson)
            .WithMessage($"A version can have at most {SupplierQuotationFile.MaxFilesOfAPerson} files that people put in.")
            .OverridePropertyName("fileIds");
    }
}

internal sealed class AddSupplierQuotationCommandValidator : QuotationAnswersValidator<AddSupplierQuotationCommand>
{
    public AddSupplierQuotationCommandValidator()
        : base(command => command.Input, line => line.RfqLineId)
    {
        RuleFor(command => command.Input.RfqId).NotNull().GreaterThan(0).WithMessage("Choose the RFQ.").OverridePropertyName("rfqId");
        RuleFor(command => command.Input.SupplierId).NotNull().GreaterThan(0).WithMessage("Choose the supplier.").OverridePropertyName("supplierId");
    }
}

internal sealed class SaveSupplierQuotationCommandValidator : QuotationAnswersValidator<SaveSupplierQuotationCommand>
{
    public SaveSupplierQuotationCommandValidator()
        : base(command => command.Input, line => line.Number)
    {
        RuleFor(command => command.Input.VersionNumber).NotNull().WithMessage("Say which version is answered.").OverridePropertyName("versionNumber");
        RuleFor(command => command.Input.RowVersion).NotNull().WithMessage("Send the version of the answers you are changing.").OverridePropertyName("rowVersion");
    }
}

internal sealed class UseQuotationPricesCommandValidator : AbstractValidator<UseQuotationPricesCommand>
{
    public UseQuotationPricesCommandValidator() =>
        RuleFor(command => command.Input.RowVersion).NotNull().WithMessage("Send the version of the answers you are changing.").OverridePropertyName("rowVersion");
}

internal sealed class ChooseQuotationSupplierCommandValidator : AbstractValidator<ChooseQuotationSupplierCommand>
{
    public ChooseQuotationSupplierCommandValidator() =>
        RuleFor(command => command.SupplierId).NotNull().GreaterThan(0).WithMessage("Choose the supplier.").OverridePropertyName("supplierId");
}

internal sealed class AddQuotationRevisionCommandValidator : AbstractValidator<AddQuotationRevisionCommand>
{
    private const int MaxOthers = 200;

    public AddQuotationRevisionCommandValidator()
    {
        RuleFor(command => command.Input.After).NotNull().WithMessage("Say which version the revision follows.").OverridePropertyName("after");

        // What goes to a supplier has a subject and a message. What is only recorded can say nothing.
        RuleFor(command => command.Input.Subject).Cascade(CascadeMode.Stop)
            .Must((command, value) => !command.Input.Send || OrgText.Clean(value) is not null).WithMessage("Enter the subject.")
            .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierQuotationRevision.MaxSubject).WithMessage($"The subject can have at most {SupplierQuotationRevision.MaxSubject} characters.")
            .Must(value => value is null || value.IndexOfAny(['\r', '\n']) < 0).WithMessage("The subject is one line.")
            .OverridePropertyName("subject");
        RuleFor(command => command.Input.Body).Cascade(CascadeMode.Stop)
            .Must((command, value) => !command.Input.Send || !string.IsNullOrWhiteSpace(value)).WithMessage("Enter the message.")
            .Must(value => (value?.Trim().Length ?? 0) <= SupplierQuotationRevision.MaxBody).WithMessage($"The message can have at most {SupplierQuotationRevision.MaxBody} characters.")
            .OverridePropertyName("body");
        RuleFor(command => command.Input.Currency)
            .Must(value => string.IsNullOrWhiteSpace(value) || Currencies.IsOne(value))
            .WithMessage("A currency is three letters, such as USD.")
            .OverridePropertyName("currency");
        RuleFor(command => command.Input.DeliveryTerms)
            .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierQuotationRevision.MaxDeliveryTerms)
            .WithMessage($"The delivery terms can have at most {SupplierQuotationRevision.MaxDeliveryTerms} characters.")
            .OverridePropertyName("deliveryTerms");

        RuleFor(command => command.Input.Lines).Cascade(CascadeMode.Stop)
            .Must(lines => lines is { Count: > 0 }).WithMessage("Ask for at least one item.")
            .Must(lines => lines!.Count <= SupplierQuotationLine.MaxLines).WithMessage($"A revision can have at most {SupplierQuotationLine.MaxLines} items.")
            .Must(lines => lines!.Where(line => line.Number is not null).Select(line => line.Number).Distinct().Count() == lines!.Count(line => line.Number is not null)).WithMessage("An item can be listed once.")
            .OverridePropertyName("lines");
        RuleForEach(command => command.Input.Lines).ChildRules(line =>
        {
            line.RuleFor(row => row.Description).Cascade(CascadeMode.Stop)
                .Must(value => OrgText.CleanRequired(value).Length > 0).WithMessage("Enter what is asked for.")
                .Must(value => OrgText.CleanRequired(value).Length <= SupplierQuotationLine.MaxDescription).WithMessage($"The description can have at most {SupplierQuotationLine.MaxDescription} characters.");
            line.RuleFor(row => row.Quantity).Cascade(CascadeMode.Stop)
                .NotNull().WithMessage("Enter the quantity.")
                .Must(quantity => quantity > 0).WithMessage("The quantity must be greater than zero.")
                .Must(quantity => quantity <= RfqLine.MaxQuantity).WithMessage("The quantity is too large.")
                .Must(quantity => decimal.Round(quantity!.Value, 3) == quantity).WithMessage("The quantity can have at most three decimal places.");
            line.RuleFor(row => row.Specification)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierQuotationLine.MaxSpecification)
                .WithMessage($"The specification can have at most {SupplierQuotationLine.MaxSpecification} characters.");
            line.RuleFor(row => row.ManufacturerName)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierQuotationLine.MaxManufacturerName)
                .WithMessage($"The manufacturer can have at most {SupplierQuotationLine.MaxManufacturerName} characters.");
            line.RuleFor(row => row.PartNumber)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= SupplierQuotationLine.MaxPartNumber)
                .WithMessage($"The part number can have at most {SupplierQuotationLine.MaxPartNumber} characters.");
        }).OverridePropertyName("lines");

        RuleFor(command => command.Input.AlsoSupplierIds)
            .Must(ids => ids is null || (ids.Count <= MaxOthers && ids.All(id => id > 0)))
            .WithMessage($"Choose at most {MaxOthers} other suppliers.")
            .OverridePropertyName("alsoSupplierIds");
    }
}

internal sealed class ListSupplierQuotationsQueryValidator : AbstractValidator<ListSupplierQuotationsQuery>
{
    public ListSupplierQuotationsQueryValidator() =>
        RuleFor(query => query.Status)
            .Must(status => QuotationStatusFilters.TryParse(status, out _))
            .WithMessage("The status is all, new, checked, revision_asked, supplier_to_choose or deleted.");
}
