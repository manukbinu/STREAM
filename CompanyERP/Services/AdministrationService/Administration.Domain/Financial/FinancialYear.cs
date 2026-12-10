using CompanyERP.Administration.Domain.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Domain.Financial;

/// <summary>What an administrator types in the form of a financial year, as typed. The entity tidies it.</summary>
public sealed record FinancialYearProfile(string Code, string Name, DateOnly StartDate, DateOnly EndDate);

/// <summary>Who changed a status, and when. It is stamped on the year or period beside the new status, so a list can say "closed by Ada on 3 January" without asking the log.</summary>
/// <param name="At">When, from the clock the service was given (never read from the machine by the entity).</param>
/// <param name="By">The person's id.</param>
/// <param name="ByName">The person's name as it is then; kept with the status because a person can be renamed or removed later and the list still has to say who.</param>
public readonly record struct StatusChange(DateTimeOffset At, long By, string ByName);

/// <summary>
/// A financial year of one company: a span of calendar days that is cut into periods, and that has a life cycle of its own (Draft, Open, Closed, Locked). The
/// life cycle lives here, in the entity's own methods, and each method raises its named activity (<c>OpenFinancialYear</c>, ...) in the same save as the
/// change, so a status can never change without its entry in the activity log, and one action is one entry. Whether a year may be opened or closed depends on
/// its periods, which the caller loads and passes in: the entity holds no collection of them, so what it is told is what it judges.
/// <para>
/// Rules (docs/implementation-plan-financial-context.md §4.2 and §7): it opens when its periods cover it without a gap; it closes when every period is Closed
/// or Locked; locking it locks its periods; reopening it reopens none of them and needs a reason (<c>reopen</c> for a Closed year, <c>reopen-locked</c> for a
/// Locked one); it is switched on or off only while it is not Open; every field is editable in Draft, only the name once Open, nothing once Closed; it is
/// deleted and restored only while Draft.
/// </para>
/// </summary>
[ActivityScope("Administration", "Basic")]
public sealed class FinancialYear : CompanyEntity, IHasAuditLabel
{
    private const string What = "financial year";

    private FinancialYear()
    {
    }

    /// <summary>The short identifier people recognise it by, as typed. Unique among the live years of its company, whatever the case.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>The code in the form used for uniqueness and lookups (upper-case). Derived from <see cref="Code"/>, so it is never news in the activity log.</summary>
    [OperationalData]
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>The first day of the year (a calendar date: no time, no time zone).</summary>
    public DateOnly StartDate { get; private set; }

    /// <summary>The last day of the year, which is part of it.</summary>
    public DateOnly EndDate { get; private set; }

    /// <summary>Where the year stands. Changed only by the life-cycle methods, which record it.</summary>
    [RecordedByActivity]
    public FinancialPeriodStatus Status { get; private set; } = FinancialPeriodStatus.Draft;

    /// <summary>Whether the year is offered in the header. Changed only by <see cref="Activate"/> and <see cref="Deactivate"/>, which record it.</summary>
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

    /// <summary>A new year, a Draft. Its company is not named here: the platform stamps it with the working company when the row is saved.</summary>
    /// <exception cref="DomainException">The code, the name or the dates are not acceptable. The validators judge them first, so this is a bug, never a user's mistake.</exception>
    public static FinancialYear Create(FinancialYearProfile profile, bool isActive = true)
    {
        var year = new FinancialYear { IsActive = isActive };
        year.Apply(profile);
        return year;
    }

    /// <summary>
    /// A new year, a Draft, that names the company it belongs to: for what makes a year when there is no working company to stamp it with, which is a company's
    /// own first year (made in the same save as the company, or by the migrator for a company that has none). The platform lets such a row through only for a
    /// company that is being made in the same save, or to the background job that states its reason (<see cref="DefaultFinancialYear"/>). A year a person makes
    /// names nothing and is stamped with the company they work in: use <see cref="Create"/> for it.
    /// </summary>
    /// <exception cref="DomainException">The code, the name or the dates are not acceptable.</exception>
    public static FinancialYear CreateFor(long companyId, FinancialYearProfile profile, bool isActive = true)
    {
        var year = Create(profile, isActive);
        year.CompanyId = companyId;
        return year;
    }

    // ---- Editing ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Replaces what the year says about itself, as far as its status allows: every field in Draft; once Open only the name (the other fields must be as they
    /// are); once Closed or Locked nothing. A refusal changes nothing.
    /// </summary>
    /// <exception cref="DomainException">The code, the name or the dates are not acceptable (see <see cref="Create"/>).</exception>
    public Result Update(FinancialYearProfile profile)
    {
        switch (Status)
        {
            case FinancialPeriodStatus.Draft:
                Apply(profile);
                return Result.Success();

            case FinancialPeriodStatus.Open:
                var changed = new List<string>();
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

    /// <summary>Switches the year on. Returns false, and records nothing, when it already was; a failure while it is Open.</summary>
    public Result<bool> Activate() => ChangeActive(true);

    /// <summary>Switches the year off. Returns false, and records nothing, when it already was; a failure while it is Open.</summary>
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
            $"{(active ? "Activated" : "Deactivated")} Financial Year '{Name}'",
            oldValues: new { isActive = !active },
            newValues: new { isActive = active });
        return true;
    }

    /// <summary>Whether the year may be deleted: only a Draft, one that was never opened.</summary>
    public Result CanBeDeleted() => Status == FinancialPeriodStatus.Draft ? Result.Success() : Result.Failure(FinancialErrors.NotDraft(What, Name, "deleted"));

    /// <inheritdoc />
    protected override Result CanBeRestored() => Status == FinancialPeriodStatus.Draft ? Result.Success() : Result.Failure(FinancialErrors.NotDraft(What, Name, "restored"));

    /// <summary>Whether periods may be added to the year, restored in it or changed in it: while it is Draft or Open. A closed or locked year has its calendar complete and frozen.</summary>
    public Result CanHavePeriodsChanged() =>
        Status is FinancialPeriodStatus.Draft or FinancialPeriodStatus.Open ? Result.Success() : Result.Failure(FinancialErrors.PeriodsFrozen(Name, Status));

    // ---- The life cycle --------------------------------------------------------------------------------------------------

    /// <summary>Draft → Open, if the periods cover the year from its first day to its last.</summary>
    /// <param name="change">Who opens it, and when.</param>
    /// <param name="periods">The live periods of this year.</param>
    public Result Open(StatusChange change, IReadOnlyCollection<FinancialPeriod> periods)
    {
        if (Status != FinancialPeriodStatus.Draft)
        {
            return Result.Failure(FinancialErrors.WrongStatus(What, Name, Status, "opened"));
        }

        if (periods.Count == 0)
        {
            return Result.Failure(FinancialErrors.YearHasNoPeriods(Name, StartDate, EndDate));
        }

        if (FinancialCalendar.FirstGap(StartDate, EndDate, periods.Select(period => (period.StartDate, period.EndDate))) is { } gap)
        {
            return Result.Failure(FinancialErrors.YearHasAGap(Name, gap.From, gap.To));
        }

        Move(FinancialPeriodStatus.Open, change, ActivityNames.OpenFinancialYear, "Opened");
        return Result.Success();
    }

    /// <summary>Open → Closed, if every period is Closed or Locked.</summary>
    /// <param name="change">Who closes it, and when.</param>
    /// <param name="periods">The live periods of this year.</param>
    public Result Close(StatusChange change, IReadOnlyCollection<FinancialPeriod> periods)
    {
        if (Status != FinancialPeriodStatus.Open)
        {
            return Result.Failure(FinancialErrors.WrongStatus(What, Name, Status, "closed"));
        }

        if (FirstPeriodNotClosed(periods, "closed") is { } refused)
        {
            return Result.Failure(refused);
        }

        Move(FinancialPeriodStatus.Closed, change, ActivityNames.CloseFinancialYear, "Closed");
        return Result.Success();
    }

    /// <summary>
    /// Closed → Locked, and every Closed period of the year is locked in the same save (each with its own entry: no status changes without one). A period that
    /// was locked already stays as it is.
    /// </summary>
    /// <param name="change">Who locks it, and when.</param>
    /// <param name="periods">The live periods of this year.</param>
    public Result Lock(StatusChange change, IReadOnlyCollection<FinancialPeriod> periods)
    {
        if (Status != FinancialPeriodStatus.Closed)
        {
            return Result.Failure(FinancialErrors.WrongStatus(What, Name, Status, "locked"));
        }

        if (FirstPeriodNotClosed(periods, "locked") is { } refused)
        {
            return Result.Failure(refused);
        }

        Move(FinancialPeriodStatus.Locked, change, ActivityNames.LockFinancialYear, "Locked");
        foreach (var period in periods.Where(period => period.Status == FinancialPeriodStatus.Closed).OrderBy(period => period.StartDate).ThenBy(period => period.Id))
        {
            period.Lock(change).ThrowIfFailed();
        }

        return Result.Success();
    }

    /// <summary>Closed → Open, for a reason. None of the periods is reopened.</summary>
    public Result Reopen(string? reason, StatusChange change) => ReopenFrom(FinancialPeriodStatus.Closed, reason, change);

    /// <summary>Locked → Open, for a reason. None of the periods is reopened.</summary>
    public Result ReopenLocked(string? reason, StatusChange change) => ReopenFrom(FinancialPeriodStatus.Locked, reason, change);

    private Result ReopenFrom(FinancialPeriodStatus expected, string? reason, StatusChange change)
    {
        var why = OrgText.Clean(reason);
        if (why is null)
        {
            return Result.Failure(FinancialErrors.ReasonRequired());
        }

        if (Status != expected)
        {
            return Result.Failure(FinancialErrors.WrongStatus(What, Name, Status, "reopened"));
        }

        Move(FinancialPeriodStatus.Open, change, ActivityNames.ReopenFinancialYear, "Reopened", new { reason = why });
        return Result.Success();
    }

    private Error? FirstPeriodNotClosed(IReadOnlyCollection<FinancialPeriod> periods, string action) =>
        periods
            .Where(period => period.Status is not (FinancialPeriodStatus.Closed or FinancialPeriodStatus.Locked))
            .OrderBy(period => period.StartDate)
            .ThenBy(period => period.Id)
            .Select(period => FinancialErrors.PeriodsNotClosed(Name, period.Name, period.Status, action))
            .FirstOrDefault();

    private void Move(FinancialPeriodStatus to, StatusChange change, string activity, string verb, object? details = null)
    {
        var from = Status;
        Status = to;
        StatusChangedAt = change.At;
        StatusChangedBy = change.By;
        StatusChangedByName = change.ByName;

        Raise(activity, $"{verb} Financial Year '{Name}'", new { status = from }, new { status = to }, details);
    }

    private void Apply(FinancialYearProfile profile)
    {
        var code = OrgText.CleanRequired(profile.Code);
        var name = OrgText.CleanRequired(profile.Name);

        if (!OrgText.IsCode(code))
        {
            throw new DomainException("financial_year.invalid_code", "A financial year code is 1 to 30 letters, digits, hyphens or underscores.");
        }

        if (name.Length == 0)
        {
            throw new DomainException("financial_year.invalid_name", "A financial year needs a name.");
        }

        if (profile.EndDate <= profile.StartDate)
        {
            throw new DomainException("financial_year.invalid_dates", "A financial year ends after it starts.");
        }

        Code = code;
        NormalizedCode = OrgText.NormalizeCode(code);
        Name = name;
        StartDate = profile.StartDate;
        EndDate = profile.EndDate;
    }
}
