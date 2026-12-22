using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using FluentValidation;

namespace CompanyERP.Administration.Application.Operations;

internal abstract class RfqInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : RfqInput
{
    private const int MaxLines = 500;
    private const int MaxFiles = 20;

    protected RfqInputValidator()
    {
        RuleFor(rfq => rfq.CustomerId).NotNull().GreaterThan(0).WithMessage("Choose the customer.");

        Short(rfq => rfq.CustomerRfqNumber, Rfq.MaxCustomerRfqNumber, "customer's RFQ number");
        Short(rfq => rfq.Title, Rfq.MaxTitle, "title");
        Short(rfq => rfq.BuyerName, Rfq.MaxBuyerName, "buyer's name");
        Short(rfq => rfq.Incoterm, Rfq.MaxIncoterm, "incoterm");
        Short(rfq => rfq.IncotermPlace, Rfq.MaxIncotermPlace, "incoterm place");
        Short(rfq => rfq.ShipTo, Rfq.MaxShipTo, "ship-to address");
        Short(rfq => rfq.Remarks, Rfq.MaxRemarks, "remarks");

        RuleFor(rfq => rfq.BuyerEmail)
            .Must(value => OrgText.Clean(value) is null || (OrgText.Clean(value)!.Length <= Rfq.MaxBuyerEmail && OrgText.IsEmail(value)))
            .WithMessage("Enter a valid email address.");

        RuleFor(rfq => rfq.Currency)
            .Must(value => OrgText.Clean(value) is not { } code || (code.Length == Rfq.CurrencyLength && code.All(char.IsAsciiLetter)))
            .WithMessage("A currency is three letters, such as USD.");

        RuleFor(rfq => rfq.Lines)
            .Must(lines => lines is null || lines.Count <= MaxLines)
            .WithMessage($"An RFQ can have at most {MaxLines} lines.");
        RuleForEach(rfq => rfq.Lines).ChildRules(line =>
        {
            line.RuleFor(row => row.Description).Cascade(CascadeMode.Stop)
                .Must(description => OrgText.CleanRequired(description).Length > 0).WithMessage("Enter what the customer asks for.")
                .Must(description => OrgText.CleanRequired(description).Length <= RfqLine.MaxDescription).WithMessage($"The description can have at most {RfqLine.MaxDescription} characters.");

            line.RuleFor(row => row.Quantity).Cascade(CascadeMode.Stop)
                .NotNull().WithMessage("Enter the quantity.")
                .Must(quantity => quantity > 0).WithMessage("The quantity must be greater than zero.")
                .Must(quantity => quantity <= RfqLine.MaxQuantity).WithMessage("The quantity is too large.")
                .Must(quantity => decimal.Round(quantity!.Value, 3) == quantity).WithMessage("The quantity can have at most three decimal places.");

            line.RuleFor(row => row.CustomerLineReference)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= RfqLine.MaxCustomerLineReference)
                .WithMessage($"The customer's line number can have at most {RfqLine.MaxCustomerLineReference} characters.");
            line.RuleFor(row => row.CustomerMaterialNumber)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= RfqLine.MaxMaterialNumber)
                .WithMessage($"The customer's material number can have at most {RfqLine.MaxMaterialNumber} characters.");
            line.RuleFor(row => row.Specification)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= RfqLine.MaxSpecification)
                .WithMessage($"The specification can have at most {RfqLine.MaxSpecification} characters.");
            line.RuleFor(row => row.ManufacturerName)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= RfqLine.MaxManufacturerName)
                .WithMessage($"The manufacturer can have at most {RfqLine.MaxManufacturerName} characters.");
            line.RuleFor(row => row.PartNumber)
                .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= RfqLine.MaxPartNumber)
                .WithMessage($"The part number can have at most {RfqLine.MaxPartNumber} characters.");

            line.RuleFor(row => row.CertificateIds)
                .Must(ids => ids is null || ids.Count <= RfqLineCertificate.MaxPerLine)
                .WithMessage($"A line can ask for at most {RfqLineCertificate.MaxPerLine} certificates.");

            line.RuleFor(row => row.Details)
                .Must(details => details is null || details.Count <= RfqLine.MaxDetails)
                .WithMessage($"A line can have at most {RfqLine.MaxDetails} more details.");
            line.RuleForEach(row => row.Details).ChildRules(detail =>
            {
                detail.RuleFor(row => row.Label).Cascade(CascadeMode.Stop)
                    .Must((row, label) => OrgText.CleanRequired(label).Length > 0 || OrgText.CleanRequired(row.Value).Length == 0).WithMessage("Give the detail a label.")
                    .Must(label => OrgText.CleanRequired(label).Length <= RfqLine.MaxDetailLabel).WithMessage($"A label can have at most {RfqLine.MaxDetailLabel} characters.");
                detail.RuleFor(row => row.Value)
                    .Must(value => OrgText.CleanRequired(value).Length <= RfqLine.MaxDetailValue)
                    .WithMessage($"A detail can have at most {RfqLine.MaxDetailValue} characters.");
            });

            line.RuleFor(row => row.NewItem)
                .Must((row, newItem) => newItem is null || row.ItemId is null)
                .WithMessage("Choose an item for the line, or ask for a new one, not both.");
            line.RuleFor(row => row.NewItem).ChildRules(newItem =>
            {
                // The ID may be left out: the next one the company's items follow is given when the RFQ is saved.
                newItem.RuleFor(item => item!.Code)
                    .Must(code => OrgText.Clean(code) is null || OrgText.IsCode(code)).WithMessage("The item ID is 1 to 30 letters, digits, hyphens or underscores, with no spaces.");
                newItem.RuleFor(item => item!.Name).Cascade(CascadeMode.Stop)
                    .Must(name => ProcurementText.TidyRequired(name).Length > 0).WithMessage("Enter the item name.")
                    .Must(name => ProcurementText.TidyRequired(name).Length <= Item.MaxName).WithMessage($"The name can have at most {Item.MaxName} characters.");
            });
        });

        RuleFor(rfq => rfq.FileIds)
            .Must(files => files is null || files.Count <= MaxFiles)
            .WithMessage($"An RFQ can have at most {MaxFiles} files.");
    }

    private void Short(System.Linq.Expressions.Expression<Func<TCommand, string?>> field, int max, string what) =>
        RuleFor(field)
            .Must(value => (OrgText.Clean(value)?.Length ?? 0) <= max)
            .WithMessage($"The {what} can have at most {max} characters.");
}

internal sealed class CreateRfqCommandValidator : RfqInputValidator<CreateRfqCommand>;

internal sealed class UpdateRfqCommandValidator : RfqInputValidator<UpdateRfqCommand>
{
    public UpdateRfqCommandValidator() =>
        RuleFor(rfq => rfq.Version).NotNull().WithMessage("Send the version of the RFQ you are changing.");
}

internal sealed class ListRfqsQueryValidator : AbstractValidator<ListRfqsQuery>
{
    public ListRfqsQueryValidator() =>
        RuleFor(query => query.Status)
            .Must(status => RfqStatusFilters.TryParse(status, out _))
            .WithMessage("The status is all, draft, submitted, returned, approved, sent or deleted.");
}
