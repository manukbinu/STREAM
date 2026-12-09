using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Financial;
using FluentValidation;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Every rule on what the form of a financial year sends. The commands derive from <see cref="FinancialYearInput"/>, so a failure is reported against the field
/// (<c>code</c>, <c>startDate</c>), which is the name of the form control. What needs the database (a code or days that are taken) is the handler's.
/// </summary>
internal abstract class FinancialYearInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : FinancialYearInput
{
    protected FinancialYearInputValidator()
    {
        RuleFor(year => year.Code).CodeRule("financial year");
        RuleFor(year => year.Name).NameRule("financial year");
        RuleFor(year => year.StartDate).NotNull().WithMessage("Enter the start date.");
        RuleFor(year => year.EndDate).NotNull().WithMessage("Enter the end date.");
        RuleFor(year => year.EndDate)
            .Must((year, end) => end is null || year.StartDate is null || end > year.StartDate)
            .WithMessage("The end date must be after the start date.");
    }
}

internal sealed class CreateFinancialYearCommandValidator : FinancialYearInputValidator<CreateFinancialYearCommand>
{
    public CreateFinancialYearCommandValidator()
    {
        RuleFor(year => year.PeriodPattern)
            .Cascade(CascadeMode.Stop)
            .Must(pattern => PeriodGenerator.TryParse(pattern, out _)).WithMessage("The period pattern is monthly, quarterly or none.")
            .Must((year, pattern) => !TooMany(year, pattern)).WithMessage($"That would make more than {PeriodGenerator.MaxPeriods} periods. Choose quarterly or none, or shorter dates.");
    }

    private static bool TooMany(CreateFinancialYearCommand year, string? pattern) =>
        year is { StartDate: { } start, EndDate: { } end }
        && end > start
        && PeriodGenerator.TryParse(pattern, out var parsed)
        && PeriodGenerator.IsTooMany(start, end, parsed);
}

internal sealed class UpdateFinancialYearCommandValidator : FinancialYearInputValidator<UpdateFinancialYearCommand>
{
    public UpdateFinancialYearCommandValidator() =>
        RuleFor(year => year.Version).NotNull().WithMessage("Send the version of the financial year you are changing.");
}

internal sealed class ListFinancialYearsQueryValidator : AbstractValidator<ListFinancialYearsQuery>
{
    public ListFinancialYearsQueryValidator()
    {
        RuleFor(query => query.Status).MustBeAStatus();
        RuleFor(query => query.Lifecycle).MustBeALifecycle();
    }
}

internal sealed class ChangeFinancialYearStatusCommandValidator : AbstractValidator<ChangeFinancialYearStatusCommand>
{
    public ChangeFinancialYearStatusCommandValidator() => RuleFor(command => command.Reason).MustBeAReason();
}

internal static class FinancialValidation
{
    /// <summary>The longest reason kept with a reopening.</summary>
    public const int MaxReason = 500;

    public static IRuleBuilderOptions<T, string?> MustBeALifecycle<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => LifecycleFilters.TryParse(value, out _)).WithMessage("The lifecycle is Draft, Open, Closed or Locked.");

    /// <summary>A reason may be missing here (the entity says <c>financial.reason_required</c> when one is needed); it may not be too long to keep.</summary>
    public static IRuleBuilderOptions<T, string?> MustBeAReason<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => value is null || value.Trim().Length <= MaxReason).WithMessage($"The reason can have at most {MaxReason} characters.");
}
