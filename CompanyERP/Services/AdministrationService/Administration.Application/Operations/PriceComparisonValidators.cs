using CompanyERP.Administration.Domain.Operations;
using FluentValidation;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>One exchange rate as a person types it, in a comparison or in a cost sheet.</summary>
internal sealed class ExchangeRateInputValidator : AbstractValidator<ComparisonRateInput>
{
    public ExchangeRateInputValidator() =>
        RuleFor(row => row.Rate).Cascade(CascadeMode.Stop)
            .Must(value => value is null or > 0).WithMessage("An exchange rate is greater than zero.")
            .Must(value => value is null or <= PriceComparing.MaxRate).WithMessage("The exchange rate is too large.")
            .Must(value => value is not { } said || decimal.Round(said, PriceComparing.MaxRateDecimals) == said).WithMessage($"An exchange rate can have at most {PriceComparing.MaxRateDecimals} decimal places.");
}

/// <summary>What a person puts into a comparison, whether it is looked at, saved or completed. Its errors name the fields of the window, without the "input" they travel in.</summary>
internal abstract class ComparisonInputValidator<TCommand> : AbstractValidator<TCommand>
{
    /// <summary>The items of an RFQ, and as many again that only revisions ask for.</summary>
    private const int MaxLines = SupplierQuotationLine.MaxLines * 2;

    private const int MaxRates = 200;

    protected ComparisonInputValidator(Func<TCommand, ComparisonInput> input)
    {
        RuleFor(command => input(command).Currency)
            .Must(value => string.IsNullOrWhiteSpace(value) || Currencies.IsOne(value))
            .WithMessage("A currency is three letters, such as USD.")
            .OverridePropertyName("currency");
        RuleFor(command => input(command).Remarks)
            .Must(value => (value?.Trim().Length ?? 0) <= PriceComparisonRevision.MaxRemarks)
            .WithMessage($"The remarks can have at most {PriceComparisonRevision.MaxRemarks} characters.")
            .OverridePropertyName("remarks");

        RuleFor(command => input(command).Rates).Cascade(CascadeMode.Stop)
            .Must(rates => rates is null || rates.Count <= MaxRates)
            .WithMessage($"There can be at most {MaxRates} exchange rates.")
            .Must(rates => rates is null || rates.All(rate => Currencies.IsOne(rate.Currency)))
            .WithMessage("An exchange rate is for a currency of three letters.")
            .Must(rates => rates is null || rates.Select(rate => Currencies.Clean(rate.Currency)).Distinct(StringComparer.Ordinal).Count() == rates.Count)
            .WithMessage("A currency has one exchange rate.")
            .OverridePropertyName("rates");
        RuleForEach(command => input(command).Rates).SetValidator(new ExchangeRateInputValidator()).OverridePropertyName("rates");

        RuleFor(command => input(command).Lines).Cascade(CascadeMode.Stop)
            .Must(lines => lines is null || lines.Count <= MaxLines)
            .WithMessage($"A comparison can have at most {MaxLines} items.")
            .Must(lines => lines is null || lines.Select(line => line.Key).Distinct(StringComparer.Ordinal).Count() == lines.Count)
            .WithMessage("An item can be decided about once.")
            .OverridePropertyName("lines");
        RuleForEach(command => input(command).Lines).ChildRules(line =>
        {
            line.RuleFor(row => row.Key).NotEmpty().WithMessage("Say which item it is.");
            line.RuleFor(row => row.Quantity).Cascade(CascadeMode.Stop)
                .NotNull().WithMessage("Enter the quantity.")
                .Must(quantity => quantity > 0).WithMessage("The quantity must be greater than zero.")
                .Must(quantity => quantity <= RfqLine.MaxQuantity).WithMessage("The quantity is too large.")
                .Must(quantity => decimal.Round(quantity!.Value, 3) == quantity).WithMessage("The quantity can have at most three decimal places.");
            line.RuleFor(row => row.Choice)
                .Must(value => ComparisonWire.ChoiceOf(value) is not null)
                .WithMessage("The choice is lowest, supplier, not_quoted or left_out.");
            line.RuleFor(row => row.SupplierId)
                .Must((row, supplier) => ComparisonWire.ChoiceOf(row.Choice) != ComparisonChoice.Supplier || supplier is > 0)
                .WithMessage("Select the supplier.");
            line.RuleFor(row => row.Reason)
                .Must(value => (value?.Trim().Length ?? 0) <= PriceComparisonLine.MaxReason)
                .WithMessage($"The reason can have at most {PriceComparisonLine.MaxReason} characters.");
        }).OverridePropertyName("lines");
    }
}

internal sealed class PreviewPriceComparisonQueryValidator() : ComparisonInputValidator<PreviewPriceComparisonQuery>(query => query.Input);

internal sealed class SavePriceComparisonCommandValidator : ComparisonInputValidator<SavePriceComparisonCommand>
{
    public SavePriceComparisonCommandValidator()
        : base(command => command.Input) =>
        RuleFor(command => command.Input.Version).NotNull().WithMessage("Send the version of the comparison you are changing.").OverridePropertyName("version");
}

internal sealed class CompletePriceComparisonCommandValidator : ComparisonInputValidator<CompletePriceComparisonCommand>
{
    public CompletePriceComparisonCommandValidator()
        : base(command => command.Input)
    {
        RuleFor(command => command.Input.Version).NotNull().WithMessage("Send the version of the comparison you are completing.").OverridePropertyName("version");
        RuleFor(command => command.Input.Stamp).NotEmpty().WithMessage("Send the stamp of the prices you were looking at.").OverridePropertyName("stamp");
    }
}

internal sealed class CreatePriceComparisonCommandValidator : AbstractValidator<CreatePriceComparisonCommand>
{
    public CreatePriceComparisonCommandValidator() =>
        RuleFor(command => command.Input.RfqId).NotNull().GreaterThan(0).WithMessage("Choose the RFQ.").OverridePropertyName("rfqId");
}

internal sealed class ListPriceComparisonsQueryValidator : AbstractValidator<ListPriceComparisonsQuery>
{
    public ListPriceComparisonsQueryValidator() =>
        RuleFor(query => query.Status)
            .Must(status => ComparisonStatusFilters.TryParse(status, out _))
            .WithMessage("The status is all, draft, completed, finalised, not_accepted or deleted.");
}
