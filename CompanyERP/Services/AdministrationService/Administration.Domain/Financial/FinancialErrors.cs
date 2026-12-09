using System.Globalization;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Financial;

/// <summary>
/// The stable codes of everything that can be refused about a financial year or period. The Angular app switches on them; a message is for a person.
/// </summary>
public static class FinancialCodes
{
    /// <summary>The dates of a year overlap another year of the company.</summary>
    public const string YearOverlap = "financial.year_overlap";

    /// <summary>The dates of a period overlap another period of the company.</summary>
    public const string PeriodOverlap = "financial.period_overlap";

    /// <summary>The code is already used by a live year of the company, or a live period of the year.</summary>
    public const string CodeTaken = "financial.code_taken";

    /// <summary>The number is already used by another live period of the year.</summary>
    public const string SequenceTaken = "financial.sequence_taken";

    /// <summary>A period would lie (even partly) outside its year.</summary>
    public const string NotInYear = "financial.not_in_year";

    /// <summary>The year cannot be opened: its periods do not cover it from its first day to its last.</summary>
    public const string YearHasGap = "financial.year_has_gap";

    /// <summary>The year cannot be closed (or locked): one of its periods is neither closed nor locked.</summary>
    public const string PeriodsNotClosed = "financial.periods_not_closed";

    /// <summary>A period cannot be opened or reopened: its year is not open.</summary>
    public const string YearNotOpen = "financial.year_not_open";

    /// <summary>A locked period cannot be reopened: its year is locked.</summary>
    public const string YearLocked = "financial.year_locked";

    /// <summary>A period cannot be brought back (or changed): its year is deleted.</summary>
    public const string YearDeleted = "financial.year_deleted";

    /// <summary>A reopening needs the reason for it.</summary>
    public const string ReasonRequired = "financial.reason_required";

    /// <summary>Only a draft, a year or period that was never opened, can be deleted or brought back.</summary>
    public const string NotDraft = "financial.not_draft";

    /// <summary>An open year or period cannot be switched on or off.</summary>
    public const string IsOpen = "financial.is_open";

    /// <summary>What the status of the year or period leaves unchanged (an open one keeps all but its name, a closed or locked one everything).</summary>
    public const string EditNotAllowed = "financial.edit_not_allowed";

    /// <summary>The year or period is not in the state the action needs: somebody changed it since it was read.</summary>
    public const string StaleRecord = "conflict.stale_record";
}

/// <summary>
/// The refusals of the life cycle, with the words a person can act on. They are made here, beside the rules, so the entity, the handlers and the tests all
/// say the same thing. A refusal about dates is reported on the date fields of the form (<c>startDate</c>, <c>endDate</c>), as the form names them.
/// </summary>
public static class FinancialErrors
{
    public const string StartDate = "startDate";
    public const string EndDate = "endDate";

    /// <summary>A date as a sentence has it: "1 December 2026".</summary>
    public static string Date(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>The span of dates as a sentence has it: "1 December 2026 to 31 December 2026".</summary>
    public static string Span(DateOnly start, DateOnly end) => $"{Date(start)} to {Date(end)}";

    /// <summary>A status as a sentence has it: "closed".</summary>
    public static string Word(FinancialPeriodStatus status) => status.ToString().ToLowerInvariant();

    public static Error YearOverlap(string otherYear, DateOnly start, DateOnly end) =>
        OnDates(ErrorType.Conflict, FinancialCodes.YearOverlap, $"These dates overlap financial year '{otherYear}' ({Span(start, end)}). The financial years of a company cannot overlap.", true, true);

    public static Error PeriodOverlap(string otherPeriod, DateOnly start, DateOnly end) =>
        OnDates(ErrorType.Conflict, FinancialCodes.PeriodOverlap, $"These dates overlap period '{otherPeriod}' ({Span(start, end)}). The periods of a company cannot overlap.", true, true);

    /// <summary>The same refusal for a save the database turned down because a request that ran at the same moment took the days first: it does not know which.</summary>
    public static Error YearOverlapElsewhere() =>
        OnDates(ErrorType.Conflict, FinancialCodes.YearOverlap, "These dates overlap another financial year of this company, made a moment ago. The financial years of a company cannot overlap.", true, true);

    public static Error PeriodOverlapElsewhere() =>
        OnDates(ErrorType.Conflict, FinancialCodes.PeriodOverlap, "These dates overlap another period of this company, made a moment ago. The periods of a company cannot overlap.", true, true);

    public static Error SequenceTakenElsewhere() =>
        OnField(ErrorType.Conflict, FinancialCodes.SequenceTaken, "sequenceNumber", "Another period of this financial year, made a moment ago, already has this number. Choose a different number.");

    public static Error YearCodeTaken() =>
        OnField(ErrorType.Conflict, FinancialCodes.CodeTaken, "code", "Another financial year of this company already has this code. Choose a different one.");

    public static Error PeriodCodeTaken() =>
        OnField(ErrorType.Conflict, FinancialCodes.CodeTaken, "code", "Another period of this financial year already has this code. Choose a different one.");

    public static Error SequenceTaken(int sequenceNumber) =>
        OnField(ErrorType.Conflict, FinancialCodes.SequenceTaken, "sequenceNumber", $"Another period of this financial year is already number {sequenceNumber.ToString(CultureInfo.InvariantCulture)}. Choose a different number.");

    /// <summary>A period (made or changed) that does not lie inside its year. The message is reported on the date that is outside.</summary>
    public static Error PeriodOutsideYear(string yearName, DateOnly yearStart, DateOnly yearEnd, bool startOutside, bool endOutside) =>
        OnDates(ErrorType.BusinessRule, FinancialCodes.NotInYear, $"A period must lie inside financial year '{yearName}' ({Span(yearStart, yearEnd)}).", startOutside, endOutside);

    /// <summary>A year whose new dates would leave one of its periods outside it.</summary>
    public static Error YearWouldLeavePeriodOutside(string periodName, DateOnly periodStart, DateOnly periodEnd, bool startCuts, bool endCuts) =>
        OnDates(ErrorType.BusinessRule, FinancialCodes.NotInYear, $"Period '{periodName}' ({Span(periodStart, periodEnd)}) would be outside the year. Change or delete the period first.", startCuts, endCuts);

    public static Error YearHasNoPeriods(string yearName, DateOnly start, DateOnly end) =>
        Rule(FinancialCodes.YearHasGap, $"Financial year '{yearName}' has no periods. Add periods that cover {Span(start, end)}, then open the year.");

    public static Error YearHasAGap(string yearName, DateOnly gapStart, DateOnly gapEnd) =>
        Rule(
            FinancialCodes.YearHasGap,
            gapStart == gapEnd
                ? $"No period covers {Date(gapStart)}. Add or change a period so that the periods of financial year '{yearName}' cover it from its first day to its last, then open the year."
                : $"No period covers {Span(gapStart, gapEnd)}. Add or change a period so that the periods of financial year '{yearName}' cover it from its first day to its last, then open the year.");

    public static Error PeriodsNotClosed(string yearName, string periodName, FinancialPeriodStatus periodStatus, string action) =>
        Rule(FinancialCodes.PeriodsNotClosed, $"Financial year '{yearName}' cannot be {action} while period '{periodName}' is {Word(periodStatus)}. Close or lock every period first.");

    public static Error YearNotOpen(string periodName, string yearName, FinancialPeriodStatus yearStatus, string action) =>
        Rule(FinancialCodes.YearNotOpen, $"Period '{periodName}' cannot be {action}: financial year '{yearName}' is {Word(yearStatus)}. Open the year first.");

    public static Error YearLocked(string periodName, string yearName) =>
        Rule(FinancialCodes.YearLocked, $"Period '{periodName}' cannot be reopened: financial year '{yearName}' is locked. Reopen the year first.");

    public static Error YearDeleted(string periodName, string yearName) =>
        Rule(FinancialCodes.YearDeleted, $"Period '{periodName}' belongs to financial year '{yearName}', which is deleted. Restore the year first.");

    public static Error ReasonRequired() =>
        OnField(ErrorType.Validation, FinancialCodes.ReasonRequired, "reason", "Give the reason for reopening.");

    public static Error NotDraft(string what, string name, string action) =>
        Rule(FinancialCodes.NotDraft, $"Only a draft can be {action}: {what} '{name}' has been opened.");

    public static Error IsOpen(string what, string name) =>
        Rule(FinancialCodes.IsOpen, $"{Capital(what)} '{name}' is open. Close it before switching it on or off.");

    /// <summary>An open one keeps everything but its name (<paramref name="fields"/> are the ones the request changed); a closed or locked one keeps everything.</summary>
    public static Error EditNotAllowed(string what, string name, FinancialPeriodStatus status, IReadOnlyList<string> fields)
    {
        var message = status == FinancialPeriodStatus.Open
            ? $"{Capital(what)} '{name}' is open: only its name can be changed."
            : $"{Capital(what)} '{name}' is {Word(status)} and cannot be changed.";

        return fields.Count == 0
            ? Rule(FinancialCodes.EditNotAllowed, message)
            : new Error(FinancialCodes.EditNotAllowed, message, ErrorType.BusinessRule, fields.ToDictionary(field => field, _ => new[] { message }));
    }

    /// <summary>The periods of a year that is closed or locked are not added to, restored or changed: its calendar is complete and frozen.</summary>
    public static Error PeriodsFrozen(string yearName, FinancialPeriodStatus yearStatus) =>
        Rule(FinancialCodes.EditNotAllowed, $"Financial year '{yearName}' is {Word(yearStatus)}: its periods can no longer be added, restored or changed.");

    /// <summary>
    /// The action starts from a status the record is no longer in. It is almost always somebody else's doing (or an older screen), so it is the same answer
    /// as a save of a version that has been replaced: reload, and look again.
    /// </summary>
    public static Error WrongStatus(string what, string name, FinancialPeriodStatus status, string action) =>
        Error.Conflict(FinancialCodes.StaleRecord, $"{Capital(what)} '{name}' is {Word(status)}, so it cannot be {action}. It was changed by someone else: reload it and look again.");

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static Error Rule(string code, string message) => Error.BusinessRule(code, message);

    private static Error OnField(ErrorType type, string code, string field, string message) =>
        new(code, message, type, new Dictionary<string, string[]> { [field] = [message] });

    private static Error OnDates(ErrorType type, string code, string message, bool start, bool end)
    {
        var fields = new Dictionary<string, string[]>();
        if (start)
        {
            fields[StartDate] = [message];
        }

        if (end)
        {
            fields[EndDate] = [message];
        }

        return new Error(code, message, type, fields);
    }
}
