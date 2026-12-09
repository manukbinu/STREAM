using System.Globalization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.SharedKernel.Organization;

/// <summary>Where a financial period stands. Only <see cref="Open"/> accepts transactions.</summary>
public enum FinancialPeriodStatus
{
    /// <summary>Defined but never opened: nothing may be posted.</summary>
    Draft = 0,

    Open = 1,

    Closed = 2,

    Locked = 3,
}

/// <summary>
/// What the platform reads from a service's financial period table, to decide whether something may be posted. The table is Administration's
/// real one or another service's replica of it; either way its entity implements this and is named by the service's DbContext. The status
/// is stored as text (<c>Draft</c>, <c>Open</c>, <c>Closed</c>, <c>Locked</c>).
/// </summary>
public interface IFinancialPeriodRecord : ICompanyScoped
{
    string Code { get; }

    string Name { get; }

    DateOnly StartDate { get; }

    DateOnly EndDate { get; }

    FinancialPeriodStatus Status { get; }

    bool IsActive { get; }
}

/// <summary>A financial period as the posting checks see it.</summary>
public sealed record FinancialPeriodInfo(
    long Id,
    long CompanyId,
    string Code,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    FinancialPeriodStatus Status,
    bool IsActive)
{
    public bool Contains(DateOnly date) => date >= StartDate && date <= EndDate;
}

/// <summary>Reads financial periods from the service's own database (its table or its replica). A period that does not exist, or was deleted, is null.</summary>
public interface IFinancialPeriodLookup
{
    Task<FinancialPeriodInfo?> FindAsync(long periodId, CancellationToken cancellationToken = default);
}

/// <summary>Stable codes for the working context. Angular switches on them.</summary>
public static class ContextCodes
{
    public const string Malformed = "context.malformed";
    public const string CompanyNotAuthorized = "context.company_not_authorized";
    public const string BranchNotAuthorized = "context.branch_not_authorized";
    public const string PeriodUnavailable = "context.period_unavailable";
    public const string CompanyRequired = "context.company_required";
    public const string BranchRequired = "context.branch_required";
    public const string PeriodRequired = "context.period_required";
}

/// <summary>Stable codes for refusing a transaction because of its financial period.</summary>
public static class PeriodCodes
{
    public const string NotOpen = "period.not_open";
    public const string Closed = "period.closed";
    public const string Locked = "period.locked";
    public const string DateOutOfRange = "period.date_out_of_range";
}

/// <summary>
/// The posting checks of a financial period, written once. The command pipeline applies them before a handler runs and returns the failure as a
/// <see cref="Result"/>; the data layer applies the same ones again on every save and throws <see cref="PeriodViolationException"/>, so the
/// answer and its wording are the same wherever it is caught.
/// </summary>
public static class PeriodRules
{
    /// <summary>The selected period does not exist for the company, or was removed.</summary>
    public static Error Unavailable() =>
        Error.BusinessRule(ContextCodes.PeriodUnavailable, "The selected financial period is not available for this company. Select another period.");

    public static Error Required() =>
        Error.Validation(ContextCodes.PeriodRequired, "Select the financial period you are working in.");

    /// <summary>Whether the period accepts transactions for the company at all (status and activity), before any date is looked at.</summary>
    public static Error? CheckStatus(FinancialPeriodInfo? period, long companyId)
    {
        if (period is null || period.CompanyId != companyId)
        {
            return Unavailable();
        }

        if (!period.IsActive || period.Status == FinancialPeriodStatus.Draft)
        {
            return Error.BusinessRule(PeriodCodes.NotOpen, $"{period.Name} is not open. Transactions cannot be created or changed in a period that is not open.");
        }

        return period.Status switch
        {
            FinancialPeriodStatus.Closed => Error.BusinessRule(PeriodCodes.Closed, $"{period.Name} is closed. Transactions cannot be created or changed in a closed period."),
            FinancialPeriodStatus.Locked => Error.BusinessRule(PeriodCodes.Locked, $"{period.Name} is locked. Transactions cannot be created or changed in a locked period."),
            _ => null,
        };
    }

    /// <summary>Whether the transaction date lies inside the period (both end dates included). The message is reported on the date field.</summary>
    public static Error? CheckDate(FinancialPeriodInfo period, DateOnly date, string field = "transactionDate")
    {
        if (period.Contains(date))
        {
            return null;
        }

        var message = $"{Format(date)} is outside {period.Name} ({Format(period.StartDate)} to {Format(period.EndDate)}). Choose a date inside the period.";
        return new Error(
            PeriodCodes.DateOutOfRange,
            message,
            ErrorType.BusinessRule,
            new Dictionary<string, string[]> { [field] = [message] });
    }

    private static string Format(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
}

/// <summary>A write was refused because of its financial period. Carries the same stable code and message as the failure a command would have returned.</summary>
public sealed class PeriodViolationException(Error error) : DomainException(error.Code, error.Message)
{
    public Error Error { get; } = error;
}
