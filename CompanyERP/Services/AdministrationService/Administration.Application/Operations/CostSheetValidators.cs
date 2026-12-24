using CompanyERP.Administration.Domain.Operations;
using FluentValidation;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>One charge as a person puts it in. Its errors name the boxes of the row.</summary>
internal sealed class CostChargeInputValidator : AbstractValidator<CostChargeInput>
{
    public CostChargeInputValidator()
    {
        RuleFor(charge => charge.ChargeTypeId).Must(id => id is > 0).WithMessage("Choose the charge type.");
        RuleFor(charge => charge.Description)
            .Must(text => (text?.Trim().Length ?? 0) <= CostSheetCharge.MaxDescription)
            .WithMessage($"The description can have at most {CostSheetCharge.MaxDescription} characters.");
        RuleFor(charge => charge.Basis).Must(basis => CostSheetWire.BasisOf(basis) is not null).WithMessage("The charge is an amount or a percentage.");

        When(charge => CostSheetWire.BasisOf(charge.Basis) == ChargeBasis.Percentage, () =>
            RuleFor(charge => charge.Value).Percentage("Enter the percentage."));
        When(charge => CostSheetWire.BasisOf(charge.Basis) == ChargeBasis.Amount, () =>
        {
            RuleFor(charge => charge.Currency).Must(currency => Currencies.IsOne(currency)).WithMessage("Choose the currency.");
            RuleFor(charge => charge.Value).Cascade(CascadeMode.Stop)
                .NotNull().WithMessage("Enter the amount.")
                .Must(value => value >= 0).WithMessage("A charge cannot be below 0.")
                .Must(value => value <= Costing.MaxAmount).WithMessage("The amount is too large.")
                .Must((charge, value) => decimal.Round(value!.Value, Decimals(charge)) == value)
                .WithMessage(charge => Decimals(charge) == 0
                    ? $"An amount in {Currencies.Clean(charge.Currency)} has no decimal places."
                    : $"An amount in {Currencies.Clean(charge.Currency) ?? "this currency"} can have at most {Decimals(charge)} decimal places.");
        });
    }

    private static int Decimals(CostChargeInput charge) => Currencies.DecimalsOf(Currencies.Clean(charge.Currency));
}

internal static class CostSheetRules
{
    /// <summary>A percentage that has been entered: not below 0, not absurd, and with no more decimals than are kept.</summary>
    public static IRuleBuilderOptions<T, decimal?> Percentage<T>(this IRuleBuilderInitial<T, decimal?> rule, string missing) =>
        rule.Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(missing)
            .Must(value => value >= 0).WithMessage("The percentage cannot be below 0.")
            .Must(value => value <= Costing.MaxPercent).WithMessage($"The percentage can be at most {Costing.MaxPercent:0}.")
            .Must(value => decimal.Round(value!.Value, Costing.PercentDecimals) == value).WithMessage($"The percentage can have at most {Costing.PercentDecimals} decimal places.");
}

/// <summary>What a person puts into a cost sheet, whether it is looked at, saved or submitted. Its errors name the fields of the window, without the "input" they travel in.</summary>
internal abstract class CostSheetInputValidator<TCommand> : AbstractValidator<TCommand>
{
    /// <summary>The items of an RFQ, and as many again that only revisions ask for, as in a price comparison.</summary>
    private const int MaxItems = SupplierQuotationLine.MaxLines * 2;

    private const int MaxRates = 200;

    protected CostSheetInputValidator(Func<TCommand, CostSheetInput> input)
    {
        // The profit may be missing while the sheet is a draft: submitting it is what asks for it.
        When(command => input(command).ProfitPercent is not null, () =>
            RuleFor(command => input(command).ProfitPercent).Percentage("Enter the profit percentage.").OverridePropertyName("profitPercent"));
        RuleFor(command => input(command).Remarks)
            .Must(value => (value?.Trim().Length ?? 0) <= CostSheetRevision.MaxRemarks)
            .WithMessage($"The remarks can have at most {CostSheetRevision.MaxRemarks} characters.")
            .OverridePropertyName("remarks");

        RuleFor(command => input(command).Charges)
            .Must(charges => charges is null || charges.Count <= CostSheetCharge.MaxCharges)
            .WithMessage($"There can be at most {CostSheetCharge.MaxCharges} charges.")
            .OverridePropertyName("charges");
        RuleForEach(command => input(command).Charges).SetValidator(new CostChargeInputValidator()).OverridePropertyName("charges");

        RuleFor(command => input(command).Items).Cascade(CascadeMode.Stop)
            .Must(items => items is null || items.Count <= MaxItems)
            .WithMessage($"A cost sheet can have at most {MaxItems} items.")
            .Must(items => items is null || items.Select(item => item.Key).Distinct(StringComparer.Ordinal).Count() == items.Count)
            .WithMessage("An item can be set once.")
            .OverridePropertyName("items");
        RuleForEach(command => input(command).Items).ChildRules(item =>
        {
            item.RuleFor(row => row.Key).NotEmpty().WithMessage("Say which item it is.");
            item.When(row => row.ProfitPercent is not null, () => item.RuleFor(row => row.ProfitPercent).Percentage("Enter the profit percentage."));
            item.RuleFor(row => row.Charges)
                .Must(charges => charges is null || charges.Count <= CostSheetCharge.MaxCharges)
                .WithMessage($"There can be at most {CostSheetCharge.MaxCharges} charges.");
            item.RuleForEach(row => row.Charges).SetValidator(new CostChargeInputValidator());
        }).OverridePropertyName("items");

        RuleFor(command => input(command).Rates).Cascade(CascadeMode.Stop)
            .Must(rates => rates is null || rates.Count <= MaxRates)
            .WithMessage($"There can be at most {MaxRates} exchange rates.")
            .Must(rates => rates is null || rates.All(rate => Currencies.IsOne(rate.Currency)))
            .WithMessage("An exchange rate is for a currency of three letters.")
            .Must(rates => rates is null || rates.Select(rate => Currencies.Clean(rate.Currency)).Distinct(StringComparer.Ordinal).Count() == rates.Count)
            .WithMessage("A currency has one exchange rate.")
            .OverridePropertyName("rates");
        RuleForEach(command => input(command).Rates).SetValidator(new ExchangeRateInputValidator()).OverridePropertyName("rates");
    }
}

internal sealed class PreviewCostSheetQueryValidator() : CostSheetInputValidator<PreviewCostSheetQuery>(query => query.Input);

internal sealed class SaveCostSheetCommandValidator : CostSheetInputValidator<SaveCostSheetCommand>
{
    public SaveCostSheetCommandValidator()
        : base(command => command.Input) =>
        RuleFor(command => command.Input.Version).NotNull().WithMessage("Send the version of the cost sheet you are changing.").OverridePropertyName("version");
}

internal sealed class SubmitCostSheetCommandValidator : CostSheetInputValidator<SubmitCostSheetCommand>
{
    public SubmitCostSheetCommandValidator()
        : base(command => command.Input)
    {
        RuleFor(command => command.Input.Version).NotNull().WithMessage("Send the version of the cost sheet you are submitting.").OverridePropertyName("version");
        RuleFor(command => command.Input.Stamp).NotEmpty().WithMessage("Send the stamp of the costs you were looking at.").OverridePropertyName("stamp");
    }
}

internal sealed class ApproveCostSheetCommandValidator : AbstractValidator<ApproveCostSheetCommand>
{
    public ApproveCostSheetCommandValidator() =>
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version of the cost sheet you are approving.");
}

internal sealed class ReturnCostSheetCommandValidator : AbstractValidator<ReturnCostSheetCommand>
{
    public ReturnCostSheetCommandValidator()
    {
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version of the cost sheet you are returning.");
        RuleFor(command => command.Reason).Cascade(CascadeMode.Stop)
            .Must(reason => !string.IsNullOrWhiteSpace(reason)).WithMessage("Say why the cost sheet is sent back.")
            .Must(reason => reason!.ReplaceLineEndings("\n").Trim().Length <= CostSheet.MaxReturnReason).WithMessage($"The reason can have at most {CostSheet.MaxReturnReason} characters.");
    }
}

internal sealed class ReopenCostSheetCommandValidator : AbstractValidator<ReopenCostSheetCommand>
{
    public ReopenCostSheetCommandValidator() =>
        RuleFor(command => command.Version).NotNull().WithMessage("Send the version of the cost sheet you are taking back.");
}

internal sealed class CreateCostSheetCommandValidator : AbstractValidator<CreateCostSheetCommand>
{
    public CreateCostSheetCommandValidator() =>
        RuleFor(command => command.Input.RfqId).NotNull().GreaterThan(0).WithMessage("Choose the RFQ.").OverridePropertyName("rfqId");
}

internal sealed class ListCostSheetsQueryValidator : AbstractValidator<ListCostSheetsQuery>
{
    public ListCostSheetsQueryValidator() =>
        RuleFor(query => query.Status)
            .Must(status => CostSheetStatusFilters.TryParse(status, out _))
            .WithMessage("The status is all, draft, submitted, returned, approved, finalised, not_accepted or deleted.");
}
