using System.Data.Common;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

internal static class FinancialYearErrors
{
    /// <summary>The year does not exist in the working company: the answer is the same for one of another company, so it cannot be used to find out which exist.</summary>
    public static readonly Error NotFound = Error.NotFound("financial_year.not_found", "The financial year was not found.");
}

internal static class FinancialPeriodErrors
{
    public static readonly Error NotFound = Error.NotFound("financial_period.not_found", "The financial period was not found.");
}

internal static class FinancialErrorsOf
{
    /// <summary>A financial endpoint was reached with no working company. The context middleware refuses that first; this is the handler not trusting it.</summary>
    public static readonly Error CompanyRequired = Error.Validation(ContextCodes.CompanyRequired, "Select the company you are working in to continue.");

    /// <summary>
    /// The caller does not hold the permission of the action. The endpoint's own attribute says this for the actions it can name; a reopening names none, because
    /// which permission it needs depends on the status the record is in, so the handler says it with the same code.
    /// </summary>
    public static Error PermissionDenied(string message) => Error.Forbidden("auth.permission_denied", message);
}

internal static class FinancialSupport
{
    /// <summary>The longest name kept with a status change; a person's name is never this long, so it is only a limit on what a column holds.</summary>
    private const int MaxChangedByName = 200;

    /// <summary>
    /// Who changes a status, and when, from the signed-in person and the clock the service was given. The name is the one they are called now, because that is what
    /// "closed by Ada on 3 January" has to say for ever.
    /// </summary>
    public static StatusChange ChangeBy(SecuritySnapshot caller, TimeProvider time)
    {
        var name = string.IsNullOrWhiteSpace(caller.DisplayName) ? caller.Username : caller.DisplayName.Trim();
        return new StatusChange(time.GetUtcNow(), caller.UserId, name.Length <= MaxChangedByName ? name : name[..MaxChangedByName]);
    }

    /// <summary>The year, if it is one of the working company's, locked until the end of the transaction: no other change of it, or of what depends on it, runs meanwhile.</summary>
    public static async Task<FinancialYear?> LockAndLoadYearAsync(IAdministrationDb db, long companyId, long yearId, bool includeDeleted, CancellationToken cancellationToken)
    {
        if (!await db.LockFinancialYearAsync(companyId, yearId, exclusive: true, cancellationToken))
        {
            return null;
        }

        var years = includeDeleted ? db.FinancialYearsIncludingDeleted() : db.FinancialYears;
        return await years.Where(year => year.CompanyId == companyId && year.Id == yearId).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// A period of the working company, and its year, with the year's row locked (shared) until the end of the transaction: the year cannot be opened, closed, locked
    /// or have its days changed beneath what is done to the period. The period is read after the lock, so it is as it is when it is saved. Null when there is no such
    /// period; the year is read whatever its state, so the caller can tell a period whose year was deleted.
    /// </summary>
    public static async Task<(FinancialPeriod? Period, FinancialYear? Year)> LockAndLoadPeriodAsync(
        IAdministrationDb db,
        long companyId,
        long periodId,
        bool includeDeleted,
        CancellationToken cancellationToken)
    {
        var periods = includeDeleted ? db.FinancialPeriodsIncludingDeleted() : db.FinancialPeriods;

        var yearId = await periods.AsNoTracking()
            .Where(period => period.CompanyId == companyId && period.Id == periodId)
            .Select(period => (long?)period.FinancialYearId)
            .FirstOrDefaultAsync(cancellationToken);
        if (yearId is null)
        {
            return (null, null);
        }

        await db.LockFinancialYearAsync(companyId, yearId.Value, exclusive: false, cancellationToken);

        var period = await periods.Where(candidate => candidate.CompanyId == companyId && candidate.Id == periodId).FirstOrDefaultAsync(cancellationToken);
        var year = await db.FinancialYearsIncludingDeleted().Where(candidate => candidate.CompanyId == companyId && candidate.Id == yearId.Value).FirstOrDefaultAsync(cancellationToken);
        return (period, year);
    }

    /// <summary>The live periods of a year, in the order of the calendar.</summary>
    public static async Task<List<FinancialPeriod>> PeriodsOfAsync(IAdministrationDb db, long yearId, CancellationToken cancellationToken) =>
        await db.FinancialPeriods.Where(period => period.FinancialYearId == yearId).OrderBy(period => period.StartDate).ThenBy(period => period.Id).ToListAsync(cancellationToken);

    // ---- What a request may not overlap -------------------------------------------------------------------------------------

    /// <summary>Another live year of the company that shares at least one day with these dates, if any (the earliest).</summary>
    public static async Task<Error?> YearOverlapAsync(IAdministrationDb db, long companyId, long exceptYearId, DateOnly start, DateOnly end, CancellationToken cancellationToken)
    {
        var clash = await db.FinancialYears
            .Where(year => year.CompanyId == companyId && year.Id != exceptYearId && year.StartDate <= end && year.EndDate >= start)
            .OrderBy(year => year.StartDate)
            .Select(year => new { year.Name, year.StartDate, year.EndDate })
            .FirstOrDefaultAsync(cancellationToken);

        return clash is null ? null : FinancialErrors.YearOverlap(clash.Name, clash.StartDate, clash.EndDate);
    }

    /// <summary>Another live period of the company (of any of its years) that shares at least one day with these dates, if any (the earliest).</summary>
    public static async Task<Error?> PeriodOverlapAsync(IAdministrationDb db, long companyId, long exceptPeriodId, DateOnly start, DateOnly end, CancellationToken cancellationToken)
    {
        var clash = await db.FinancialPeriods
            .Where(period => period.CompanyId == companyId && period.Id != exceptPeriodId && period.StartDate <= end && period.EndDate >= start)
            .OrderBy(period => period.StartDate)
            .Select(period => new { period.Name, period.StartDate, period.EndDate })
            .FirstOrDefaultAsync(cancellationToken);

        return clash is null ? null : FinancialErrors.PeriodOverlap(clash.Name, clash.StartDate, clash.EndDate);
    }

    // ---- What the database says when two requests race ---------------------------------------------------------------------

    /// <summary>
    /// The refusal a save the database turned down stands for, or null when it is something else. The handlers look before they write, but two requests can both
    /// look first; the constraint is what really decides, and the loser is told what the first look would have told them. Which constraint it was is in the
    /// failure's data (PostgreSQL's own report of it), so this needs nothing of the database provider.
    /// </summary>
    public static Error? RaceLostOn(DbUpdateException exception)
    {
        if (exception.InnerException is not DbException { SqlState: "23505" or "23P01" } failure)
        {
            return null;
        }

        return (failure.Data["ConstraintName"] as string) switch
        {
            "ex_financial_years_no_overlap" => FinancialErrors.YearOverlapElsewhere(),
            "ex_financial_periods_no_overlap" => FinancialErrors.PeriodOverlapElsewhere(),
            "ux_financial_years_company_id_normalized_code" => FinancialErrors.YearCodeTaken(),
            "ux_financial_periods_financial_year_id_normalized_code" => FinancialErrors.PeriodCodeTaken(),
            "ux_financial_periods_financial_year_id_sequence_number" => FinancialErrors.SequenceTakenElsewhere(),
            _ => null,
        };
    }
}

/// <summary>Which of the four statuses a list is narrowed to. Nothing, blank and "all" are every status; the words are not case-sensitive; anything else is not a status.</summary>
internal static class LifecycleFilters
{
    public static bool TryParse(string? value, out FinancialPeriodStatus? status)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "" or "all":
                status = null;
                return true;
            case "draft":
                status = FinancialPeriodStatus.Draft;
                return true;
            case "open":
                status = FinancialPeriodStatus.Open;
                return true;
            case "closed":
                status = FinancialPeriodStatus.Closed;
                return true;
            case "locked":
                status = FinancialPeriodStatus.Locked;
                return true;
            default:
                status = null;
                return false;
        }
    }

    public static FinancialPeriodStatus? Of(string? value) => TryParse(value, out var status) ? status : null;
}
