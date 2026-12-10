using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Financial;

/// <summary>What an administrator types in the form of a financial period, as typed. The entity tidies it.</summary>
public sealed record FinancialPeriodProfile(int SequenceNumber, string Code, string Name, DateOnly StartDate, DateOnly EndDate);

/// <summary>
/// A period of a financial year: the span of days a transaction is posted into. Only an Open period accepts transactions, and the platform checks that on every
/// save (<see cref="IFinancialPeriodRecord"/> is what it reads). Like its year, it has a life cycle (Draft, Open, Closed, Locked) that lives in its own methods,
/// each of which raises its named activity in the same save as the change, about this period.
/// <para>
/// Rules (docs/implementation-plan-financial-context.md §4.2 and §7): it opens only in an Open year; a Closed one is reopened only while its year is Open and a
/// Locked one only while its year is not Locked, each for a reason and with the permission of its own; it is switched on or off only while it is not Open;
/// every field is editable in Draft, only the name once Open, nothing once Closed; it is deleted and restored only while Draft; it lies inside its year.
/// </para>
/// </summary>
[ActivityScope("Administration", "Basic")]
public sealed class FinancialPeriod : CompanyEntity, IFinancialPeriodRecord, IHasAuditLabel
{
    private const string What = "financial period";

    private FinancialPeriod()
    {
    }

    /// <summary>The year it belongs to. Never changes: a period does not move to another year.</summary>
    public long FinancialYearId { get; private set; }

    /// <summary>Its number in the year, 1 for the first. Unique within the year among live periods.</summary>
    public int SequenceNumber { get; private set; }

    /// <summary>The short identifier people recognise it by, as typed (<c>2026-12</c>). Unique within its year among live periods, whatever the case.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>The code in the form used for uniqueness (upper-case). Derived from <see cref="Code"/>, so it is never news in the activity log.</summary>
    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>The first day of the period (a calendar date: no time, no time zone).</summary>
    public DateOnly StartDate { get; private set; }

    /// <summary>The last day of the period, which is part of it.</summary>
    public DateOnly EndDate { get; private set; }

    /// <summary>Where the period stands. Changed only by the life-cycle methods, which record it.</summary>
    [RecordedByActivity]
    public FinancialPeriodStatus Status { get; private set; } = FinancialPeriodStatus.Draft;

    /// <summary>Whether the period is offered in the header and accepts transactions. Changed only by <see cref="Activate"/> and <see cref="Deactivate"/>, which record it.</summary>
    [RecordedByActivity]
    public bool IsActive { get; private set; }

    /// <summary>When the status last changed, and by whom: bookkeeping that the named activity already says, so it is not news of its own.</summary>
    [OperationalData]
    public DateTimeOffset? StatusChangedAt { get; private set; }

    [OperationalData]
    public long? StatusChangedBy { get; private set; }

    [OperationalData]
    public string? StatusChangedByName { get; private set; }

    public string AuditLabel => Name;

    /// <summary>
    /// A new period of the year, a Draft. Its company is the year's: when the year names its company (see <see cref="FinancialYear.CreateFor"/>) the period names it
    /// too, and otherwise the platform stamps it with the working company when the row is saved. The year must already have its id (it has one as soon as it is
    /// added to the context), because the period belongs to it for good.
    /// </summary>
    /// <returns>The period, or why it cannot be one: the year's calendar is frozen, or the dates are not inside the year.</returns>
    /// <exception cref="DomainException">The code, the name or the dates are not acceptable. The validators judge them first, so this is a bug, never a user's mistake.</exception>
    public static Result<FinancialPeriod> Create(FinancialYear year, FinancialPeriodProfile profile, bool isActive = true)
    {
        var allowed = year.CanHavePeriodsChanged();
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        if (OutsideYear(year, profile.StartDate, profile.EndDate) is { } outside)
        {
            return outside;
        }

        var period = new FinancialPeriod { FinancialYearId = year.Id, CompanyId = year.CompanyId, IsActive = isActive };
        period.Apply(profile);
        return period;
    }

    // ---- Editing ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Replaces what the period says about itself, as far as its status allows: every field in Draft (inside its year); once Open only the name (the other fields
    /// must be as they are); once Closed or Locked nothing. A refusal changes nothing.
    /// </summary>
    /// <param name="profile">The form.</param>
    /// <param name="year">The year this period belongs to.</param>
    /// <exception cref="DomainException">The code, the name or the dates are not acceptable (see <see cref="Create"/>).</exception>
    public Result Update(FinancialPeriodProfile profile, FinancialYear year)
    {
        switch (Status)
        {
            case FinancialPeriodStatus.Draft:
                var allowed = year.CanHavePeriodsChanged();
                if (allowed.IsFailure)
                {
                    return allowed;
                }

                if (OutsideYear(year, profile.StartDate, profile.EndDate) is { } outside)
                {
                    return Result.Failure(outside);
                }

                Apply(profile);
                return Result.Success();

            case FinancialPeriodStatus.Open:
                var changed = new List<string>();
                if (profile.SequenceNumber != SequenceNumber)
                {
                    changed.Add("sequenceNumber");
                }

                if (!string.Equals(OrgText.CleanRequired(profile.Code), Code, StringComparison.Ordinal))
                {
                    changed.Add("code");
                }

                if (profile.StartDate != StartDate)
                {
                    changed.Add(FinancialErrors.StartDate);
                }

                if (profile.EndDate != EndDate)
                {
                    changed.Add(FinancialErrors.EndDate);
                }

                if (changed.Count > 0)
                {
                    return Result.Failure(FinancialErrors.EditNotAllowed(What, Name, Status, changed));
                }

                Apply(profile);
                return Result.Success();

            default:
                return Result.Failure(FinancialErrors.EditNotAllowed(What, Name, Status, []));
        }
    }

    /// <summary>Switches the period on. Returns false, and records nothing, when it already was; a failure while it is Open.</summary>
    public Result<bool> Activate() => ChangeActive(true);

    /// <summary>Switches the period off. Returns false, and records nothing, when it already was; a failure while it is Open.</summary>
    public Result<bool> Deactivate() => ChangeActive(false);

    private Result<bool> ChangeActive(bool active)
    {
        if (IsActive == active)
        {
            return false;
        }

        if (Status == FinancialPeriodStatus.Open)
        {
            return FinancialErrors.IsOpen(What, Name);
        }

        IsActive = active;
        Raise(
            ActivityNames.ChangeStatus,
            $"{(active ? "Activated" : "Deactivated")} Financial Period '{Name}'",
            oldValues: new { isActive = !active },
            newValues: new { isActive = active },
            details: new { financialYearId = FinancialYearId },
            financialPeriodId: Id);
        return true;
    }

    /// <summary>Whether the period may be deleted: only a Draft, one that was never opened.</summary>
    public Result CanBeDeleted() => Status == FinancialPeriodStatus.Draft ? Result.Success() : Result.Failure(FinancialErrors.NotDraft(What, Name, "deleted"));

    /// <inheritdoc />
    protected override Result CanBeRestored() => Status == FinancialPeriodStatus.Draft ? Result.Success() : Result.Failure(FinancialErrors.NotDraft(What, Name, "restored"));

    // ---- The life cycle --------------------------------------------------------------------------------------------------

    /// <summary>Draft → Open, if its year is Open.</summary>
    /// <param name="change">Who opens it, and when.</param>
    /// <param name="year">The year this period belongs to.</param>
    public Result Open(StatusChange change, FinancialYear year)
    {
        if (Status != FinancialPeriodStatus.Draft)
        {
            return Result.Failure(FinancialErrors.WrongStatus(What, Name, Status, "opened"));
        }

        if (year.Status != FinancialPeriodStatus.Open)
        {
            return Result.Failure(FinancialErrors.YearNotOpen(Name, year.Name, year.Status, "opened"));
        }

        Move(FinancialPeriodStatus.Open, change, ActivityNames.OpenFinancialPeriod, "Opened");
        return Result.Success();
    }

    /// <summary>Open → Closed.</summary>
    public Result Close(StatusChange change)
    {
        if (Status != FinancialPeriodStatus.Open)
        {
            return Result.Failure(FinancialErrors.WrongStatus(What, Name, Status, "closed"));
        }

        Move(FinancialPeriodStatus.Closed, change, ActivityNames.CloseFinancialPeriod, "Closed");
        return Result.Success();
    }

    /// <summary>Closed → Locked.</summary>
    public Result Lock(StatusChange change)
    {
        if (Status != FinancialPeriodStatus.Closed)
        {
            return Result.Failure(FinancialErrors.WrongStatus(What, Name, Status, "locked"));
        }

        Move(FinancialPeriodStatus.Locked, change, ActivityNames.LockFinancialPeriod, "Locked");
        return Result.Success();
    }

    /// <summary>Closed → Open, for a reason, if its year is Open.</summary>
    public Result Reopen(string? reason, StatusChange change, FinancialYear year)
    {
        var why = OrgText.Clean(reason);
        if (why is null)
        {
            return Result.Failure(FinancialErrors.ReasonRequired());
        }

        if (Status != FinancialPeriodStatus.Closed)
        {
            return Result.Failure(FinancialErrors.WrongStatus(What, Name, Status, "reopened"));
        }

        if (year.Status != FinancialPeriodStatus.Open)
        {
            return Result.Failure(FinancialErrors.YearNotOpen(Name, year.Name, year.Status, "reopened"));
        }

        Move(FinancialPeriodStatus.Open, change, ActivityNames.ReopenFinancialPeriod, "Reopened", why);
        return Result.Success();
    }

    /// <summary>Locked → Open, for a reason, if its year is not Locked.</summary>
    public Result ReopenLocked(string? reason, StatusChange change, FinancialYear year)
    {
        var why = OrgText.Clean(reason);
        if (why is null)
        {
            return Result.Failure(FinancialErrors.ReasonRequired());
        }

        if (Status != FinancialPeriodStatus.Locked)
        {
            return Result.Failure(FinancialErrors.WrongStatus(What, Name, Status, "reopened"));
        }

        if (year.Status == FinancialPeriodStatus.Locked)
        {
            return Result.Failure(FinancialErrors.YearLocked(Name, year.Name));
        }

        Move(FinancialPeriodStatus.Open, change, ActivityNames.ReopenFinancialPeriod, "Reopened", why);
        return Result.Success();
    }

    private void Move(FinancialPeriodStatus to, StatusChange change, string activity, string verb, string? reason = null)
    {
        var from = Status;
        Status = to;
        StatusChangedAt = change.At;
        StatusChangedBy = change.By;
        StatusChangedByName = change.ByName;

        // The entry is about this period, and says which year it is in; a reopening says why.
        Raise(
            activity,
            $"{verb} Financial Period '{Name}'",
            new { status = from },
            new { status = to },
            reason is null ? new { financialYearId = FinancialYearId } : new { financialYearId = FinancialYearId, reason },
            financialPeriodId: Id);
    }

    private static Error? OutsideYear(FinancialYear year, DateOnly start, DateOnly end)
    {
        var startOutside = start < year.StartDate || start > year.EndDate;
        var endOutside = end < year.StartDate || end > year.EndDate;
        return startOutside || endOutside ? FinancialErrors.PeriodOutsideYear(year.Name, year.StartDate, year.EndDate, startOutside, endOutside) : null;
    }

    private void Apply(FinancialPeriodProfile profile)
    {
        var code = OrgText.CleanRequired(profile.Code);
        var name = OrgText.CleanRequired(profile.Name);

        if (!OrgText.IsCode(code))
        {
            throw new DomainException("financial_period.invalid_code", "A financial period code is 1 to 30 letters, digits, hyphens or underscores.");
        }

        if (name.Length == 0)
        {
            throw new DomainException("financial_period.invalid_name", "A financial period needs a name.");
        }

        if (profile.SequenceNumber < 1)
        {
            throw new DomainException("financial_period.invalid_sequence", "A financial period is numbered from 1.");
        }

        if (profile.EndDate < profile.StartDate)
        {
            throw new DomainException("financial_period.invalid_dates", "A financial period ends on or after the day it starts.");
        }

        SequenceNumber = profile.SequenceNumber;
        Code = code;
        NormalizedCode = OrgText.NormalizeCode(code);
        Name = name;
        StartDate = profile.StartDate;
        EndDate = profile.EndDate;
    }
}

internal static class ResultExtensions
{
    /// <summary>A step the caller has already checked, so a failure of it is a bug and must not be passed on silently.</summary>
    public static void ThrowIfFailed(this Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"A step that was checked first failed: {result.Error.Code}.");
        }
    }
}
