using CompanyERP.Administration.Application.Common;
using FluentValidation;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Every rule on what the form of a financial period sends. The commands derive from <see cref="FinancialPeriodInput"/>, so a failure is reported against the field
/// (<c>code</c>, <c>endDate</c>), which is the name of the form control. What needs the database (the year, the days and the code that are taken) is the handler's.
/// </summary>
internal abstract class FinancialPeriodInputValidator<TCommand> : AbstractValidator<TCommand>
    where TCommand : FinancialPeriodInput
{
    /// <summary>The highest number a period of a year can have: nobody has more than a few hundred, and the number has to stay a number a person can read.</summary>
    public const int MaxSequenceNumber = 9999;

    protected FinancialPeriodInputValidator()
    {
        RuleFor(period => period.Code).CodeRule("financial period");
        RuleFor(period => period.Name).NameRule("financial period");
        RuleFor(period => period.SequenceNumber)
            .InclusiveBetween(1, MaxSequenceNumber).When(period => period.SequenceNumber is not null)
            .WithMessage($"The period number is between 1 and {MaxSequenceNumber}.");
        RuleFor(period => period.StartDate).NotNull().WithMessage("Enter the start date.");
        RuleFor(period => period.EndDate).NotNull().WithMessage("Enter the end date.");
        RuleFor(period => period.EndDate)
            .Must((period, end) => end is null || period.StartDate is null || end >= period.StartDate)
            .WithMessage("The end date cannot be before the start date.");
    }
}

internal sealed class CreateFinancialPeriodCommandValidator : FinancialPeriodInputValidator<CreateFinancialPeriodCommand>
{
    public CreateFinancialPeriodCommandValidator() =>
        RuleFor(period => period.FinancialYearId)
            .NotNull().WithMessage("Choose the financial year the period belongs to.")
            .GreaterThan(0L).WithMessage("Choose the financial year the period belongs to.");
}

internal sealed class UpdateFinancialPeriodCommandValidator : FinancialPeriodInputValidator<UpdateFinancialPeriodCommand>
{
    public UpdateFinancialPeriodCommandValidator()
    {
        RuleFor(period => period.Version).NotNull().WithMessage("Send the version of the financial period you are changing.");
        RuleFor(period => period.SequenceNumber).NotNull().WithMessage("Enter the period number.");
    }
}

internal sealed class ListFinancialPeriodsQueryValidator : AbstractValidator<ListFinancialPeriodsQuery>
{
    public ListFinancialPeriodsQueryValidator()
    {
        RuleFor(query => query.Status).MustBeAStatus();
        RuleFor(query => query.Lifecycle).MustBeALifecycle();
    }
}

internal sealed class ChangeFinancialPeriodStatusCommandValidator : AbstractValidator<ChangeFinancialPeriodStatusCommand>
{
    public ChangeFinancialPeriodStatusCommandValidator() => RuleFor(command => command.Reason).MustBeAReason();
}
