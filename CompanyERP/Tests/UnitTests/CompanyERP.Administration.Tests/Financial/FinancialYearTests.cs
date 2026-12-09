using System.Reflection;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using static CompanyERP.Administration.Tests.Support.Calendars;

namespace CompanyERP.Administration.Tests.Financial;

/// <summary>
/// The life cycle of a financial year, which lives in the entity: every transition and every refusal, the reason a reopening needs, locking a year locking its periods, and
/// the named activity each change raises so that a status can never change without its entry.
/// </summary>
public sealed class FinancialYearTests
{
    private static Error Refused(Result result)
    {
        result.IsFailure.ShouldBeTrue("the action should have been refused");
        return result.Error;
    }

    private static RaisedActivity Raised(FinancialYear year) => year.TakeRaisedActivities().ShouldHaveSingleItem();

    // ---- a new year ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_new_year_holds_what_it_was_given_is_a_draft_and_has_been_changed_by_nobody()
    {
        var year = FinancialYear.Create(new FinancialYearProfile("FY2026-27", "2026-27", D(2026, 4, 1), D(2027, 3, 31)));

        year.Code.ShouldBe("FY2026-27");
        year.NormalizedCode.ShouldBe("FY2026-27");
        year.Name.ShouldBe("2026-27");
        year.StartDate.ShouldBe(D(2026, 4, 1));
        year.EndDate.ShouldBe(D(2027, 3, 31));
        year.Status.ShouldBe(FinancialPeriodStatus.Draft);
        year.IsActive.ShouldBeTrue();
        year.StatusChangedAt.ShouldBeNull();
        year.StatusChangedBy.ShouldBeNull();
        year.StatusChangedByName.ShouldBeNull();
        year.HasRaisedActivities.ShouldBeFalse();
        year.AuditLabel.ShouldBe("2026-27");
    }

    [Fact]
    public void A_year_may_be_made_switched_off()
    {
        Year(active: false).IsActive.ShouldBeFalse();
    }

    [Fact]
    public void A_new_year_names_no_company_because_the_platform_stamps_the_one_being_worked_in()
    {
        FinancialYear.Create(new FinancialYearProfile("FY1", "One", D(2026, 1, 1), D(2026, 12, 31))).CompanyId.ShouldBe(0);
    }

    [Fact]
    public void What_is_typed_is_tidied_before_it_is_kept()
    {
        var year = FinancialYear.Create(new FinancialYearProfile("  fy2026 ", "  Twenty twenty-six  ", D(2026, 1, 1), D(2026, 12, 31)));

        year.Code.ShouldBe("fy2026");
        year.NormalizedCode.ShouldBe("FY2026");
        year.Name.ShouldBe("Twenty twenty-six");
    }

    [Theory]
    [InlineData("", "financial_year.invalid_code")]
    [InlineData("has space", "financial_year.invalid_code")]
    [InlineData("a.b", "financial_year.invalid_code")]
    public void A_code_that_is_not_one_is_refused_as_a_bug_not_a_mistake(string code, string expected)
    {
        Should.Throw<DomainException>(() => FinancialYear.Create(new FinancialYearProfile(code, "Name", D(2026, 1, 1), D(2026, 12, 31)))).Code.ShouldBe(expected);
    }

    [Fact]
    public void A_year_needs_a_name_and_ends_after_it_starts()
    {
        Should.Throw<DomainException>(() => FinancialYear.Create(new FinancialYearProfile("FY", " ", D(2026, 1, 1), D(2026, 12, 31)))).Code.ShouldBe("financial_year.invalid_name");
        Should.Throw<DomainException>(() => FinancialYear.Create(new FinancialYearProfile("FY", "Name", D(2026, 12, 31), D(2026, 12, 31)))).Code.ShouldBe("financial_year.invalid_dates");
        Should.Throw<DomainException>(() => FinancialYear.Create(new FinancialYearProfile("FY", "Name", D(2026, 12, 31), D(2026, 1, 1)))).Code.ShouldBe("financial_year.invalid_dates");
    }

    [Fact]
    public void It_belongs_to_one_company_nothing_can_set_that_from_outside_and_it_is_not_a_record_made_in_a_branch_or_a_period()
    {
        typeof(FinancialYear).IsAssignableTo(typeof(CompanyEntity)).ShouldBeTrue();
        typeof(FinancialYear).IsAssignableTo(typeof(IBranchScoped)).ShouldBeFalse();
        typeof(FinancialYear).IsAssignableTo(typeof(IFinancialPeriodScoped)).ShouldBeFalse("it is the calendar, not a record posted in it");
        typeof(FinancialYear).GetProperty(nameof(FinancialYear.CompanyId))!.SetMethod!.IsPublic.ShouldBeFalse();
    }

    [Fact]
    public void The_status_and_the_switch_are_recorded_by_the_activity_that_changes_them_and_the_bookkeeping_is_not_news()
    {
        typeof(FinancialYear).GetProperty(nameof(FinancialYear.Status))!.IsDefined(typeof(RecordedByActivityAttribute), inherit: true).ShouldBeTrue();
        typeof(FinancialYear).GetProperty(nameof(FinancialYear.IsActive))!.IsDefined(typeof(RecordedByActivityAttribute), inherit: true).ShouldBeTrue();
        typeof(FinancialYear).GetProperty(nameof(FinancialYear.NormalizedCode))!.IsDefined(typeof(OperationalDataAttribute), inherit: true).ShouldBeTrue();

        foreach (var name in new[] { nameof(FinancialYear.StatusChangedAt), nameof(FinancialYear.StatusChangedBy), nameof(FinancialYear.StatusChangedByName) })
        {
            typeof(FinancialYear).GetProperty(name)!.IsDefined(typeof(OperationalDataAttribute), inherit: true).ShouldBeTrue(name);
        }

        var scope = typeof(FinancialYear).GetCustomAttribute<ActivityScopeAttribute>().ShouldNotBeNull();
        scope.Module.ShouldBe("Administration");
        scope.Section.ShouldBe("Basic");
    }

    // ---- editing ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_draft_may_be_changed_in_every_field()
    {
        var year = Year();

        year.Update(new FinancialYearProfile("FY27", "Twenty-seven", D(2027, 1, 1), D(2027, 12, 31))).IsSuccess.ShouldBeTrue();

        year.Code.ShouldBe("FY27");
        year.NormalizedCode.ShouldBe("FY27");
        year.Name.ShouldBe("Twenty-seven");
        year.StartDate.ShouldBe(D(2027, 1, 1));
        year.EndDate.ShouldBe(D(2027, 12, 31));
        year.HasRaisedActivities.ShouldBeFalse("a change of fields is the platform's own Update entry, not a named activity");
    }

    [Fact]
    public void An_open_year_may_only_be_renamed_and_a_request_that_changes_more_says_which_fields_it_may_not()
    {
        var (year, _) = Opened();

        year.Update(new FinancialYearProfile("FY2026", "Renamed", D(2026, 1, 1), D(2026, 12, 31))).IsSuccess.ShouldBeTrue();
        year.Name.ShouldBe("Renamed");

        var refused = Refused(year.Update(new FinancialYearProfile("OTHER", "Again", D(2026, 2, 1), D(2027, 1, 31))));
        refused.Code.ShouldBe("financial.edit_not_allowed");
        refused.Type.ShouldBe(ErrorType.BusinessRule);
        refused.FieldErrors!.Keys.Order().ShouldBe(["code", "endDate", "startDate"]);
        refused.Message.ShouldBe("Financial year 'Renamed' is open: only its name can be changed.");
        year.Name.ShouldBe("Renamed", "a refusal changes nothing");
        year.Code.ShouldBe("FY2026");
    }

    [Fact]
    public void An_open_year_may_be_saved_with_its_code_in_the_form_it_has_so_the_form_need_not_change_what_it_may_not()
    {
        var (year, _) = Opened();

        year.Update(new FinancialYearProfile(" FY2026 ", "2026", D(2026, 1, 1), D(2026, 12, 31))).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public void A_closed_or_locked_year_cannot_be_changed_at_all(string state)
    {
        var (year, _) = state == "Closed" ? ClosedYear() : LockedYear();

        var refused = Refused(year.Update(new FinancialYearProfile("FY2026", "Renamed", D(2026, 1, 1), D(2026, 12, 31))));

        refused.Code.ShouldBe("financial.edit_not_allowed");
        refused.Message.ShouldBe($"Financial year '2026' is {state.ToLowerInvariant()} and cannot be changed.");
        year.Name.ShouldBe("2026");
    }

    // ---- switching on and off ----------------------------------------------------------------------------------------------

    [Fact]
    public void Switching_off_and_on_is_recorded_by_a_named_activity_each_time_and_asking_for_what_is_already_so_records_nothing()
    {
        var year = Year();

        year.Deactivate().Value.ShouldBeTrue();
        var off = Raised(year);
        off.ActivityType.ShouldBe("ChangeStatus");
        off.Description.ShouldBe("Deactivated Financial Year '2026'");
        off.OldValues!.Value.GetRawText().ShouldBe("""{"isActive":true}""");
        off.NewValues!.Value.GetRawText().ShouldBe("""{"isActive":false}""");
        off.FinancialPeriodId.ShouldBeNull("a year is not a period");

        year.Deactivate().Value.ShouldBeFalse();
        year.HasRaisedActivities.ShouldBeFalse();

        year.Activate().Value.ShouldBeTrue();
        Raised(year).Description.ShouldBe("Activated Financial Year '2026'");
        year.Activate().Value.ShouldBeFalse();
        year.HasRaisedActivities.ShouldBeFalse();
    }

    [Fact]
    public void An_open_year_cannot_be_switched_off_but_asking_for_the_state_it_has_is_not_an_error()
    {
        var (year, _) = Opened();

        var refused = year.Deactivate();

        refused.IsFailure.ShouldBeTrue();
        refused.Error.Code.ShouldBe("financial.is_open");
        refused.Error.Type.ShouldBe(ErrorType.BusinessRule);
        year.IsActive.ShouldBeTrue();
        year.Activate().Value.ShouldBeFalse("it is already on");
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public void A_closed_or_locked_year_can_be_switched_off_and_on(string state)
    {
        var (year, _) = state == "Closed" ? ClosedYear() : LockedYear();

        year.Deactivate().Value.ShouldBeTrue();
        year.Activate().Value.ShouldBeTrue();
    }

    // ---- delete and restore ------------------------------------------------------------------------------------------------------

    [Fact]
    public void Only_a_draft_may_be_deleted_and_only_a_draft_may_come_back()
    {
        Year().CanBeDeleted().IsSuccess.ShouldBeTrue();

        foreach (var (year, _) in new[] { Opened(), ClosedYear(), LockedYear() })
        {
            var refused = Refused(year.CanBeDeleted());
            refused.Code.ShouldBe("financial.not_draft");
            refused.Message.ShouldBe($"Only a draft can be deleted: financial year '2026' has been opened.");
        }
    }

    [Fact]
    public void A_deleted_draft_is_restored_as_it_was_and_an_opened_one_is_refused_restoring_by_the_same_rule()
    {
        var draft = Year();
        draft.MarkDeleted(7, At);
        draft.Restore().IsSuccess.ShouldBeTrue();
        draft.IsDeleted.ShouldBeFalse();

        var (opened, _) = Opened();
        opened.MarkDeleted(7, At);
        var refused = Refused(opened.Restore());
        refused.Code.ShouldBe("financial.not_draft");
        opened.IsDeleted.ShouldBeTrue("a refusal changes nothing");
    }

    // ---- opening ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_year_is_opened_when_its_periods_cover_it_and_the_change_is_stamped_and_recorded_in_one_entry()
    {
        var (year, periods) = Draft();
        var change = By(42, "Grace Hopper", minutes: 5);

        year.Open(change, periods).IsSuccess.ShouldBeTrue();

        year.Status.ShouldBe(FinancialPeriodStatus.Open);
        year.StatusChangedAt.ShouldBe(change.At);
        year.StatusChangedBy.ShouldBe(42);
        year.StatusChangedByName.ShouldBe("Grace Hopper");

        var entry = Raised(year);
        entry.ActivityType.ShouldBe("OpenFinancialYear");
        entry.Description.ShouldBe("Opened Financial Year '2026'");
        entry.OldValues!.Value.GetRawText().ShouldBe("""{"status":"Draft"}""");
        entry.NewValues!.Value.GetRawText().ShouldBe("""{"status":"Open"}""");
        entry.Details.ShouldBeNull();
        entry.FinancialPeriodId.ShouldBeNull();
    }

    [Fact]
    public void Opening_a_year_does_not_open_its_periods()
    {
        var (year, periods) = Draft();

        year.Open(Change, periods).IsSuccess.ShouldBeTrue();

        periods.ShouldAllBe(period => period.Status == FinancialPeriodStatus.Draft);
        periods.ShouldAllBe(period => !period.HasRaisedActivities);
    }

    [Fact]
    public void A_year_with_no_periods_cannot_be_opened_and_the_message_says_what_to_add()
    {
        var refused = Refused(Year().Open(Change, []));

        refused.Code.ShouldBe("financial.year_has_gap");
        refused.Type.ShouldBe(ErrorType.BusinessRule);
        refused.Message.ShouldBe("Financial year '2026' has no periods. Add periods that cover 1 January 2026 to 31 December 2026, then open the year.");
    }

    [Fact]
    public void A_year_whose_periods_leave_a_gap_cannot_be_opened_and_the_message_names_the_first_gap()
    {
        var year = Year();
        var periods = PeriodsOf(year);
        periods.RemoveAt(5); // June

        var refused = Refused(year.Open(Change, periods));

        refused.Code.ShouldBe("financial.year_has_gap");
        refused.Message.ShouldContain("No period covers 1 June 2026 to 30 June 2026.");
        year.Status.ShouldBe(FinancialPeriodStatus.Draft);
        year.HasRaisedActivities.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, "1 January 2026 to 31 January 2026")]
    [InlineData(11, "1 December 2026 to 31 December 2026")]
    public void A_gap_at_either_end_of_the_year_is_a_gap_too(int missing, string days)
    {
        var year = Year();
        var periods = PeriodsOf(year);
        periods.RemoveAt(missing);

        Refused(year.Open(Change, periods)).Message.ShouldContain($"No period covers {days}.");
    }

    [Fact]
    public void A_single_day_gap_is_named_as_one_day()
    {
        var year = Year();
        var periods = new List<FinancialPeriod>
        {
            Period(year, 1, D(2026, 1, 1), D(2026, 6, 14)),
            Period(year, 2, D(2026, 6, 16), D(2026, 12, 31)),
        };

        Refused(year.Open(Change, periods)).Message.ShouldStartWith("No period covers 15 June 2026.");
    }

    [Theory]
    [InlineData("Open")]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public void Only_a_draft_can_be_opened_and_what_is_not_says_that_somebody_changed_it(string state)
    {
        var (year, periods) = state switch { "Open" => Opened(), "Closed" => ClosedYear(), _ => LockedYear() };

        var refused = Refused(year.Open(Change, periods));

        refused.Code.ShouldBe("conflict.stale_record");
        refused.Type.ShouldBe(ErrorType.Conflict);
        refused.Message.ShouldBe($"Financial year '2026' is {state.ToLowerInvariant()}, so it cannot be opened. It was changed by someone else: reload it and look again.");
    }

    // ---- closing ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_year_is_closed_when_every_period_is_closed_and_the_entry_says_so()
    {
        var (year, periods) = AllPeriodsClosed();

        year.Close(Change, periods).IsSuccess.ShouldBeTrue();

        year.Status.ShouldBe(FinancialPeriodStatus.Closed);
        var entry = Raised(year);
        entry.ActivityType.ShouldBe("CloseFinancialYear");
        entry.Description.ShouldBe("Closed Financial Year '2026'");
        entry.OldValues!.Value.GetRawText().ShouldBe("""{"status":"Open"}""");
        entry.NewValues!.Value.GetRawText().ShouldBe("""{"status":"Closed"}""");
    }

    [Fact]
    public void A_locked_period_counts_as_closed_for_closing_the_year()
    {
        var (year, periods) = AllPeriodsClosed();
        periods[3].Lock(Change).IsSuccess.ShouldBeTrue();
        Forget(year, periods);

        year.Close(Change, periods).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Open")]
    [InlineData("Draft")]
    public void A_year_cannot_be_closed_while_a_period_is_neither_closed_nor_locked_and_the_message_names_the_first(string state)
    {
        var (year, periods) = AllPeriodsClosed();
        periods[6].Reopen("Late invoice", Change, year).IsSuccess.ShouldBeTrue(); // July, Open again
        if (state == "Draft")
        {
            periods[2] = Period(year, 3, D(2026, 3, 1), D(2026, 3, 31), "2026-03").WithId(2003); // March, a Draft that was never opened
        }

        Forget(year, periods);

        var refused = Refused(year.Close(Change, periods));

        refused.Code.ShouldBe("financial.periods_not_closed");
        refused.Type.ShouldBe(ErrorType.BusinessRule);
        refused.Message.ShouldBe(state == "Draft"
            ? "Financial year '2026' cannot be closed while period 'Period 3' is draft. Close or lock every period first."
            : "Financial year '2026' cannot be closed while period 'July 2026' is open. Close or lock every period first.");
        year.Status.ShouldBe(FinancialPeriodStatus.Open);
        year.HasRaisedActivities.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public void Only_an_open_year_can_be_closed(string state)
    {
        var (year, periods) = state switch { "Draft" => Draft(), "Closed" => ClosedYear(), _ => LockedYear() };

        var refused = Refused(year.Close(Change, periods));

        refused.Code.ShouldBe("conflict.stale_record");
        refused.Message.ShouldContain($"is {state.ToLowerInvariant()}, so it cannot be closed");
    }

    // ---- locking ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Locking_a_year_locks_its_periods_with_it_and_each_has_its_own_entry()
    {
        var (year, periods) = ClosedYear();
        var change = By(9, "Katherine Johnson", minutes: 30);

        year.Lock(change, periods).IsSuccess.ShouldBeTrue();

        year.Status.ShouldBe(FinancialPeriodStatus.Locked);
        year.StatusChangedBy.ShouldBe(9);
        var yearEntry = Raised(year);
        yearEntry.ActivityType.ShouldBe("LockFinancialYear");
        yearEntry.Description.ShouldBe("Locked Financial Year '2026'");

        periods.ShouldAllBe(period => period.Status == FinancialPeriodStatus.Locked);
        periods.ShouldAllBe(period => period.StatusChangedAt == change.At && period.StatusChangedBy == 9 && period.StatusChangedByName == "Katherine Johnson");
        foreach (var period in periods)
        {
            var entry = period.TakeRaisedActivities().ShouldHaveSingleItem();
            entry.ActivityType.ShouldBe("LockFinancialPeriod");
            entry.FinancialPeriodId.ShouldBe(period.Id, "the entry is about that period");
        }
    }

    [Fact]
    public void A_period_that_was_locked_already_stays_as_it_is_and_raises_nothing()
    {
        var (year, periods) = ClosedYear();
        periods[0].Lock(By(1, "Someone", -60)).IsSuccess.ShouldBeTrue();
        Forget(year, periods);

        year.Lock(Change, periods).IsSuccess.ShouldBeTrue();

        periods[0].StatusChangedBy.ShouldBe(1, "its own lock is the one it keeps");
        periods[0].HasRaisedActivities.ShouldBeFalse();
        periods.Skip(1).ShouldAllBe(period => period.HasRaisedActivities);
    }

    [Fact]
    public void A_closed_year_with_a_period_that_is_open_again_cannot_be_locked_until_the_period_is_closed()
    {
        // A period that was locked on its own may be reopened while its year is merely Closed (the rule is "its year is not Locked"): the year then has an Open period.
        var (year, periods) = AllPeriodsClosed();
        periods[4].Lock(Change).IsSuccess.ShouldBeTrue();
        year.Close(Change, periods).IsSuccess.ShouldBeTrue();
        periods[4].ReopenLocked("An audit adjustment", Change, year).IsSuccess.ShouldBeTrue();
        Forget(year, periods);

        var refused = Refused(year.Lock(Change, periods));

        refused.Code.ShouldBe("financial.periods_not_closed");
        refused.Message.ShouldBe("Financial year '2026' cannot be locked while period 'May 2026' is open. Close or lock every period first.");
        year.Status.ShouldBe(FinancialPeriodStatus.Closed);
        periods.ShouldAllBe(period => !period.HasRaisedActivities);

        periods[4].Close(Change).IsSuccess.ShouldBeTrue();
        year.Lock(Change, periods).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Open")]
    [InlineData("Locked")]
    public void Only_a_closed_year_can_be_locked(string state)
    {
        var (year, periods) = state switch { "Draft" => Draft(), "Open" => Opened(), _ => LockedYear() };

        var refused = Refused(year.Lock(Change, periods));

        refused.Code.ShouldBe("conflict.stale_record");
        refused.Message.ShouldContain($"is {state.ToLowerInvariant()}, so it cannot be locked");
        periods.ShouldAllBe(period => !period.HasRaisedActivities);
    }

    // ---- reopening -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_closed_year_is_reopened_for_a_reason_that_travels_with_the_entry_and_its_periods_stay_as_they_are()
    {
        var (year, periods) = ClosedYear();

        year.Reopen("  The auditors asked for a correction  ", Change).IsSuccess.ShouldBeTrue();

        year.Status.ShouldBe(FinancialPeriodStatus.Open);
        var entry = Raised(year);
        entry.ActivityType.ShouldBe("ReopenFinancialYear");
        entry.Description.ShouldBe("Reopened Financial Year '2026'");
        entry.OldValues!.Value.GetRawText().ShouldBe("""{"status":"Closed"}""");
        entry.NewValues!.Value.GetRawText().ShouldBe("""{"status":"Open"}""");
        entry.Details!.Value.GetRawText().ShouldBe("""{"reason":"The auditors asked for a correction"}""");

        periods.ShouldAllBe(period => period.Status == FinancialPeriodStatus.Closed, "reopening a year reopens no period");
    }

    [Fact]
    public void A_locked_year_is_reopened_by_the_method_for_locked_ones_and_that_one_alone()
    {
        var (year, periods) = LockedYear();

        Refused(year.Reopen("Because", Change)).Code.ShouldBe("conflict.stale_record");

        year.ReopenLocked("Because", Change).IsSuccess.ShouldBeTrue();
        year.Status.ShouldBe(FinancialPeriodStatus.Open);
        Raised(year).OldValues!.Value.GetRawText().ShouldBe("""{"status":"Locked"}""");
        periods.ShouldAllBe(period => period.Status == FinancialPeriodStatus.Locked, "reopening a year reopens no period");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Reopening_needs_a_reason_and_the_refusal_is_reported_on_the_reason(string? reason)
    {
        var (closed, _) = ClosedYear();
        var (locked, _) = LockedYear();

        foreach (var refused in new[] { Refused(closed.Reopen(reason, Change)), Refused(locked.ReopenLocked(reason, Change)) })
        {
            refused.Code.ShouldBe("financial.reason_required");
            refused.Type.ShouldBe(ErrorType.Validation);
            refused.FieldErrors!.Keys.ShouldBe(["reason"]);
        }

        closed.Status.ShouldBe(FinancialPeriodStatus.Closed);
        closed.HasRaisedActivities.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Open")]
    public void A_year_that_is_neither_closed_nor_locked_cannot_be_reopened(string state)
    {
        var year = state == "Draft" ? Year() : Opened().Year;

        Refused(year.Reopen("Because", Change)).Code.ShouldBe("conflict.stale_record");
        Refused(year.ReopenLocked("Because", Change)).Code.ShouldBe("conflict.stale_record");
    }

    // ---- who may have periods changed ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Draft", true)]
    [InlineData("Open", true)]
    [InlineData("Closed", false)]
    [InlineData("Locked", false)]
    public void Periods_may_be_added_restored_and_changed_while_the_year_is_a_draft_or_open_and_not_after(string state, bool allowed)
    {
        var year = state switch { "Draft" => Year(), "Open" => Opened().Year, "Closed" => ClosedYear().Year, _ => LockedYear().Year };

        var answer = year.CanHavePeriodsChanged();

        answer.IsSuccess.ShouldBe(allowed);
        if (!allowed)
        {
            answer.Error.Code.ShouldBe("financial.edit_not_allowed");
            answer.Error.Message.ShouldBe($"Financial year '2026' is {state.ToLowerInvariant()}: its periods can no longer be added, restored or changed.");
        }
    }
}
