using System.Reflection;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using static CompanyERP.Administration.Tests.Support.Calendars;

namespace CompanyERP.Administration.Tests.Financial;

/// <summary>
/// The life cycle of a financial period: every transition and every refusal, the year it depends on, the reason a reopening needs, and the named activity each change raises,
/// about this period.
/// </summary>
public sealed class FinancialPeriodTests
{
    private static Error Refused(Result result)
    {
        result.IsFailure.ShouldBeTrue("the action should have been refused");
        return result.Error;
    }

    private static RaisedActivity Raised(FinancialPeriod period) => period.TakeRaisedActivities().ShouldHaveSingleItem();

    private static FinancialPeriodProfile Profile(int number = 1, string code = "2026-06", string name = "June 2026", DateOnly? start = null, DateOnly? end = null) =>
        new(number, code, name, start ?? D(2026, 6, 1), end ?? D(2026, 6, 30));

    // ---- a new period ------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_new_period_holds_what_it_was_given_belongs_to_its_year_for_good_and_is_a_draft()
    {
        var year = Year();

        var period = FinancialPeriod.Create(year, Profile(number: 6)).Value;

        period.FinancialYearId.ShouldBe(1000);
        period.SequenceNumber.ShouldBe(6);
        period.Code.ShouldBe("2026-06");
        period.NormalizedCode.ShouldBe("2026-06");
        period.Name.ShouldBe("June 2026");
        period.StartDate.ShouldBe(D(2026, 6, 1));
        period.EndDate.ShouldBe(D(2026, 6, 30));
        period.Status.ShouldBe(FinancialPeriodStatus.Draft);
        period.IsActive.ShouldBeTrue();
        period.StatusChangedAt.ShouldBeNull();
        period.HasRaisedActivities.ShouldBeFalse();
        period.CompanyId.ShouldBe(0, "the platform stamps the company");
        period.AuditLabel.ShouldBe("June 2026");
    }

    [Fact]
    public void A_period_is_what_the_platform_reads_to_guard_a_posting()
    {
        typeof(FinancialPeriod).IsAssignableTo(typeof(IFinancialPeriodRecord)).ShouldBeTrue();
        typeof(FinancialPeriod).IsAssignableTo(typeof(CompanyEntity)).ShouldBeTrue();
        typeof(FinancialPeriod).IsAssignableTo(typeof(IFinancialPeriodScoped)).ShouldBeFalse("it is the table periods are referred to by, not a record posted in one");
        typeof(FinancialPeriod).GetProperty(nameof(FinancialPeriod.CompanyId))!.SetMethod!.IsPublic.ShouldBeFalse();
        typeof(FinancialPeriod).GetProperty(nameof(FinancialPeriod.FinancialYearId))!.SetMethod!.IsPublic.ShouldBeFalse("a period never moves to another year");
        typeof(FinancialPeriod).GetProperty(nameof(FinancialPeriod.Status))!.IsDefined(typeof(RecordedByActivityAttribute), inherit: true).ShouldBeTrue();
        typeof(FinancialPeriod).GetProperty(nameof(FinancialPeriod.IsActive))!.IsDefined(typeof(RecordedByActivityAttribute), inherit: true).ShouldBeTrue();
        typeof(FinancialPeriod).GetCustomAttribute<ActivityScopeAttribute>()!.Section.ShouldBe("Basic");
    }

    [Theory]
    [InlineData("2025-12-31", "2026-06-30")]
    [InlineData("2026-06-01", "2027-01-01")]
    [InlineData("2025-01-01", "2027-12-31")]
    [InlineData("2027-02-01", "2027-02-28")]
    public void A_period_must_lie_inside_its_year_and_the_refusal_is_reported_on_the_date_that_is_outside(string start, string end)
    {
        var year = Year();
        var from = DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture);
        var to = DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture);

        var made = FinancialPeriod.Create(year, Profile(start: from, end: to));

        made.IsFailure.ShouldBeTrue();
        made.Error.Code.ShouldBe("financial.not_in_year");
        made.Error.Type.ShouldBe(ErrorType.BusinessRule);
        made.Error.Message.ShouldBe("A period must lie inside financial year '2026' (1 January 2026 to 31 December 2026).");
        var startOutside = from < year.StartDate || from > year.EndDate;
        var endOutside = to < year.StartDate || to > year.EndDate;
        made.Error.FieldErrors!.ContainsKey("startDate").ShouldBe(startOutside);
        made.Error.FieldErrors.ContainsKey("endDate").ShouldBe(endOutside);
    }

    [Fact]
    public void A_period_may_start_and_end_on_the_first_and_last_day_of_its_year_and_be_one_day_long()
    {
        var year = Year();

        FinancialPeriod.Create(year, Profile(start: D(2026, 1, 1), end: D(2026, 12, 31))).IsSuccess.ShouldBeTrue();
        FinancialPeriod.Create(year, Profile(start: D(2026, 3, 3), end: D(2026, 3, 3))).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public void A_period_cannot_be_made_in_a_year_that_is_closed_or_locked(string state)
    {
        var year = state == "Closed" ? ClosedYear().Year : LockedYear().Year;

        var made = FinancialPeriod.Create(year, Profile());

        made.IsFailure.ShouldBeTrue();
        made.Error.Code.ShouldBe("financial.edit_not_allowed");
    }

    [Fact]
    public void A_period_may_be_made_in_an_open_year()
    {
        FinancialPeriod.Create(Opened().Year, Profile()).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void A_code_a_name_a_number_or_days_that_are_not_acceptable_are_refused_as_bugs_not_mistakes()
    {
        var year = Year();

        Should.Throw<DomainException>(() => FinancialPeriod.Create(year, Profile(code: "a b"))).Code.ShouldBe("financial_period.invalid_code");
        Should.Throw<DomainException>(() => FinancialPeriod.Create(year, Profile(name: " "))).Code.ShouldBe("financial_period.invalid_name");
        Should.Throw<DomainException>(() => FinancialPeriod.Create(year, Profile(number: 0))).Code.ShouldBe("financial_period.invalid_sequence");
        Should.Throw<DomainException>(() => FinancialPeriod.Create(year, Profile(start: D(2026, 6, 30), end: D(2026, 6, 1)))).Code.ShouldBe("financial_period.invalid_dates");
    }

    // ---- editing ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_draft_may_be_changed_in_every_field_inside_its_year()
    {
        var year = Year();
        var period = FinancialPeriod.Create(year, Profile()).Value;

        period.Update(Profile(number: 7, code: "JUL", name: "July", start: D(2026, 7, 1), end: D(2026, 7, 31)), year).IsSuccess.ShouldBeTrue();

        period.SequenceNumber.ShouldBe(7);
        period.Code.ShouldBe("JUL");
        period.NormalizedCode.ShouldBe("JUL");
        period.Name.ShouldBe("July");
        period.StartDate.ShouldBe(D(2026, 7, 1));
        period.EndDate.ShouldBe(D(2026, 7, 31));

        var outside = period.Update(Profile(start: D(2025, 12, 1), end: D(2025, 12, 31)), year);
        Refused(outside).Code.ShouldBe("financial.not_in_year");
        period.StartDate.ShouldBe(D(2026, 7, 1), "a refusal changes nothing");
    }

    [Fact]
    public void An_open_period_may_only_be_renamed_and_a_request_that_changes_more_says_which_fields_it_may_not()
    {
        var (year, periods) = Opened();
        var june = periods[5];

        june.Update(new FinancialPeriodProfile(6, "2026-06", "Mid-year", D(2026, 6, 1), D(2026, 6, 30)), year).IsSuccess.ShouldBeTrue();
        june.Name.ShouldBe("Mid-year");

        var refused = Refused(june.Update(new FinancialPeriodProfile(9, "OTHER", "Again", D(2026, 6, 2), D(2026, 7, 1)), year));

        refused.Code.ShouldBe("financial.edit_not_allowed");
        refused.FieldErrors!.Keys.Order().ShouldBe(["code", "endDate", "sequenceNumber", "startDate"]);
        refused.Message.ShouldBe("Financial period 'Mid-year' is open: only its name can be changed.");
        june.Code.ShouldBe("2026-06");
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public void A_closed_or_locked_period_cannot_be_changed_at_all(string state)
    {
        var (year, periods) = state == "Closed" ? ClosedYear() : LockedYear();

        var refused = Refused(periods[0].Update(new FinancialPeriodProfile(1, "2026-01", "Renamed", D(2026, 1, 1), D(2026, 1, 31)), year));

        refused.Code.ShouldBe("financial.edit_not_allowed");
        refused.Message.ShouldBe($"Financial period 'January 2026' is {state.ToLowerInvariant()} and cannot be changed.");
    }

    // ---- switching on and off ----------------------------------------------------------------------------------------------

    [Fact]
    public void Switching_off_and_on_is_recorded_by_a_named_activity_about_this_period_and_asking_for_what_is_already_so_records_nothing()
    {
        var (year, periods) = Draft();
        var period = periods[0];

        period.Deactivate().Value.ShouldBeTrue();
        var entry = Raised(period);
        entry.ActivityType.ShouldBe("ChangeStatus");
        entry.Description.ShouldBe("Deactivated Financial Period 'January 2026'");
        entry.FinancialPeriodId.ShouldBe(2001);
        entry.Details!.Value.GetRawText().ShouldBe($$"""{"financialYearId":{{year.Id}}}""");

        period.Deactivate().Value.ShouldBeFalse();
        period.HasRaisedActivities.ShouldBeFalse();
        period.Activate().Value.ShouldBeTrue();
        Raised(period).Description.ShouldBe("Activated Financial Period 'January 2026'");
    }

    [Fact]
    public void An_open_period_cannot_be_switched_off()
    {
        var (_, periods) = Opened();

        var refused = periods[0].Deactivate();

        refused.IsFailure.ShouldBeTrue();
        refused.Error.Code.ShouldBe("financial.is_open");
        periods[0].IsActive.ShouldBeTrue();
        periods[0].Activate().Value.ShouldBeFalse("it is already on");
    }

    [Fact]
    public void A_closed_period_can_be_switched_off_and_on()
    {
        var (_, periods) = AllPeriodsClosed();

        periods[0].Deactivate().Value.ShouldBeTrue();
        periods[0].Activate().Value.ShouldBeTrue();
    }

    // ---- delete and restore ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Only_a_draft_period_may_be_deleted_or_restored()
    {
        var (year, draftPeriods) = Draft();
        draftPeriods[0].CanBeDeleted().IsSuccess.ShouldBeTrue();
        draftPeriods[0].MarkDeleted(7, At);
        draftPeriods[0].Restore().IsSuccess.ShouldBeTrue();

        var (_, opened) = Opened();
        var refused = Refused(opened[0].CanBeDeleted());
        refused.Code.ShouldBe("financial.not_draft");
        refused.Message.ShouldBe("Only a draft can be deleted: financial period 'January 2026' has been opened.");

        opened[0].MarkDeleted(7, At);
        Refused(opened[0].Restore()).Code.ShouldBe("financial.not_draft");
        _ = year;
    }

    // ---- opening ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_period_opens_when_its_year_is_open_and_the_change_is_stamped_and_recorded_in_one_entry_about_the_period()
    {
        var (year, periods) = Opened(openPeriods: false);
        var change = By(42, "Grace Hopper", minutes: 5);

        periods[11].Open(change, year).IsSuccess.ShouldBeTrue();

        periods[11].Status.ShouldBe(FinancialPeriodStatus.Open);
        periods[11].StatusChangedAt.ShouldBe(change.At);
        periods[11].StatusChangedBy.ShouldBe(42);
        periods[11].StatusChangedByName.ShouldBe("Grace Hopper");

        var entry = Raised(periods[11]);
        entry.ActivityType.ShouldBe("OpenFinancialPeriod");
        entry.Description.ShouldBe("Opened Financial Period 'December 2026'");
        entry.OldValues!.Value.GetRawText().ShouldBe("""{"status":"Draft"}""");
        entry.NewValues!.Value.GetRawText().ShouldBe("""{"status":"Open"}""");
        entry.FinancialPeriodId.ShouldBe(2012);
        entry.Details!.Value.GetRawText().ShouldBe($$"""{"financialYearId":{{year.Id}}}""");
    }

    [Fact]
    public void A_period_cannot_be_opened_while_its_year_is_still_a_draft()
    {
        var (year, periods) = Draft();

        var refused = Refused(periods[0].Open(Change, year));

        refused.Code.ShouldBe("financial.year_not_open");
        refused.Type.ShouldBe(ErrorType.BusinessRule);
        refused.Message.ShouldBe("Period 'January 2026' cannot be opened: financial year '2026' is draft. Open the year first.");
        periods[0].Status.ShouldBe(FinancialPeriodStatus.Draft);
        periods[0].HasRaisedActivities.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Open")]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public void Only_a_draft_period_can_be_opened(string state)
    {
        var (year, periods) = state switch { "Open" => Opened(), "Closed" => AllPeriodsClosed(), _ => LockedYear() };

        var refused = Refused(periods[0].Open(Change, year));

        refused.Code.ShouldBe("conflict.stale_record");
        refused.Message.ShouldBe($"Financial period 'January 2026' is {state.ToLowerInvariant()}, so it cannot be opened. It was changed by someone else: reload it and look again.");
    }

    // ---- closing and locking ---------------------------------------------------------------------------------------------------

    [Fact]
    public void An_open_period_is_closed_and_a_closed_one_locked_each_with_its_entry()
    {
        var (_, periods) = Opened();

        periods[2].Close(Change).IsSuccess.ShouldBeTrue();
        var closed = Raised(periods[2]);
        closed.ActivityType.ShouldBe("CloseFinancialPeriod");
        closed.Description.ShouldBe("Closed Financial Period 'March 2026'");
        closed.OldValues!.Value.GetRawText().ShouldBe("""{"status":"Open"}""");
        closed.NewValues!.Value.GetRawText().ShouldBe("""{"status":"Closed"}""");
        closed.FinancialPeriodId.ShouldBe(2003);

        periods[2].Lock(Change).IsSuccess.ShouldBeTrue();
        var locked = Raised(periods[2]);
        locked.ActivityType.ShouldBe("LockFinancialPeriod");
        locked.OldValues!.Value.GetRawText().ShouldBe("""{"status":"Closed"}""");
        locked.NewValues!.Value.GetRawText().ShouldBe("""{"status":"Locked"}""");
        periods[2].Status.ShouldBe(FinancialPeriodStatus.Locked);
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public void Only_an_open_period_can_be_closed(string state)
    {
        var (_, periods) = state switch { "Draft" => Draft(), "Closed" => AllPeriodsClosed(), _ => LockedYear() };

        Refused(periods[0].Close(Change)).Code.ShouldBe("conflict.stale_record");
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Open")]
    [InlineData("Locked")]
    public void Only_a_closed_period_can_be_locked(string state)
    {
        var (_, periods) = state switch { "Draft" => Draft(), "Open" => Opened(), _ => LockedYear() };

        Refused(periods[0].Lock(Change)).Code.ShouldBe("conflict.stale_record");
    }

    // ---- reopening -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_closed_period_is_reopened_for_a_reason_that_travels_with_the_entry_while_its_year_is_open()
    {
        var (year, periods) = AllPeriodsClosed();

        periods[3].Reopen("  A late supplier invoice  ", Change, year).IsSuccess.ShouldBeTrue();

        periods[3].Status.ShouldBe(FinancialPeriodStatus.Open);
        var entry = Raised(periods[3]);
        entry.ActivityType.ShouldBe("ReopenFinancialPeriod");
        entry.Description.ShouldBe("Reopened Financial Period 'April 2026'");
        entry.OldValues!.Value.GetRawText().ShouldBe("""{"status":"Closed"}""");
        entry.NewValues!.Value.GetRawText().ShouldBe("""{"status":"Open"}""");
        entry.Details!.Value.GetRawText().ShouldBe($$"""{"financialYearId":{{year.Id}},"reason":"A late supplier invoice"}""");
        entry.FinancialPeriodId.ShouldBe(2004);
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public void A_closed_period_cannot_be_reopened_while_its_year_is_not_open(string state)
    {
        var (year, periods) = state == "Closed" ? ClosedYear() : LockedYear();

        var refused = Refused(periods[0].Status == FinancialPeriodStatus.Closed
            ? periods[0].Reopen("Because", Change, year)
            : periods[0].ReopenLocked("Because", Change, year));

        refused.Code.ShouldBe(state == "Closed" ? "financial.year_not_open" : "financial.year_locked");
        refused.Type.ShouldBe(ErrorType.BusinessRule);
        refused.Message.ShouldBe(state == "Closed"
            ? "Period 'January 2026' cannot be reopened: financial year '2026' is closed. Open the year first."
            : "Period 'January 2026' cannot be reopened: financial year '2026' is locked. Reopen the year first.");
        periods[0].Status.ShouldNotBe(FinancialPeriodStatus.Open);
        periods[0].HasRaisedActivities.ShouldBeFalse();
    }

    [Fact]
    public void A_locked_period_is_reopened_by_the_method_for_locked_ones_while_its_year_is_open()
    {
        var (year, periods) = LockedYear();
        year.ReopenLocked("Because", Change).IsSuccess.ShouldBeTrue();
        Forget(year, periods);

        Refused(periods[0].Reopen("A correction", Change, year)).Code.ShouldBe("conflict.stale_record");

        periods[0].ReopenLocked("A correction", Change, year).IsSuccess.ShouldBeTrue();
        periods[0].Status.ShouldBe(FinancialPeriodStatus.Open);
        Raised(periods[0]).OldValues!.Value.GetRawText().ShouldBe("""{"status":"Locked"}""");
    }

    [Fact]
    public void A_locked_period_may_be_reopened_while_its_year_is_only_closed_and_never_while_it_is_locked()
    {
        // "Not Locked", as approved: a year that is Closed may hold a Locked period that is reopened (the year is not Open then, which a Closed period would need).
        var (year, periods) = AllPeriodsClosed();
        periods[0].Lock(Change).IsSuccess.ShouldBeTrue();
        year.Close(Change, periods).IsSuccess.ShouldBeTrue();
        Forget(year, periods);

        periods[0].ReopenLocked("A correction", Change, year).IsSuccess.ShouldBeTrue();
        periods[0].Status.ShouldBe(FinancialPeriodStatus.Open);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Reopening_needs_a_reason_and_the_refusal_is_reported_on_the_reason(string? reason)
    {
        var (year, periods) = AllPeriodsClosed();
        var (lockedYear, lockedPeriods) = LockedYear();
        lockedYear.ReopenLocked("Because", Change).IsSuccess.ShouldBeTrue();

        foreach (var refused in new[] { Refused(periods[0].Reopen(reason, Change, year)), Refused(lockedPeriods[0].ReopenLocked(reason, Change, lockedYear)) })
        {
            refused.Code.ShouldBe("financial.reason_required");
            refused.Type.ShouldBe(ErrorType.Validation);
            refused.FieldErrors!.Keys.ShouldBe(["reason"]);
        }

        periods[0].Status.ShouldBe(FinancialPeriodStatus.Closed);
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Open")]
    public void A_period_that_is_neither_closed_nor_locked_cannot_be_reopened(string state)
    {
        var (year, periods) = state == "Draft" ? Draft() : Opened();

        Refused(periods[0].Reopen("Because", Change, year)).Code.ShouldBe("conflict.stale_record");
        Refused(periods[0].ReopenLocked("Because", Change, year)).Code.ShouldBe("conflict.stale_record");
    }
}
