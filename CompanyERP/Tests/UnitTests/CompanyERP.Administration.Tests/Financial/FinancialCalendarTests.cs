using CompanyERP.Administration.Domain.Financial;
using static CompanyERP.Administration.Tests.Support.Calendars;

namespace CompanyERP.Administration.Tests.Financial;

public sealed class FinancialCalendarTests
{
    // ---- overlap -----------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("2026-01-01", "2026-12-31", "2026-06-01", "2026-06-30", true)]
    [InlineData("2026-01-01", "2026-12-31", "2026-12-31", "2027-01-31", true)]
    [InlineData("2026-12-31", "2027-01-31", "2026-01-01", "2026-12-31", true)]
    [InlineData("2026-01-01", "2026-12-31", "2027-01-01", "2027-12-31", false)]
    [InlineData("2027-01-01", "2027-12-31", "2026-01-01", "2026-12-31", false)]
    [InlineData("2026-03-10", "2026-03-10", "2026-03-10", "2026-03-10", true)]
    [InlineData("2026-03-10", "2026-03-10", "2026-03-11", "2026-03-11", false)]
    [InlineData("2026-01-01", "2026-12-31", "2025-01-01", "2027-12-31", true)]
    public void Two_spans_overlap_when_they_share_a_day_and_both_ends_are_inside(string startA, string endA, string startB, string endB, bool expected)
    {
        FinancialCalendar.Overlaps(DateOnly.Parse(startA, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(endA, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(startB, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(endB, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(expected);
    }

    // ---- coverage ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void Periods_that_touch_from_the_first_day_to_the_last_cover_the_year()
    {
        FinancialCalendar.FirstGap(D(2026, 1, 1), D(2026, 12, 31), [(D(2026, 1, 1), D(2026, 6, 30)), (D(2026, 7, 1), D(2026, 12, 31))]).ShouldBeNull();
    }

    [Fact]
    public void The_periods_may_come_in_any_order_and_may_overlap_and_still_cover_the_year()
    {
        FinancialCalendar.FirstGap(D(2026, 1, 1), D(2026, 12, 31), [(D(2026, 7, 1), D(2026, 12, 31)), (D(2026, 1, 1), D(2026, 7, 15))]).ShouldBeNull();
    }

    [Fact]
    public void No_periods_at_all_leave_the_whole_year_uncovered()
    {
        FinancialCalendar.FirstGap(D(2026, 1, 1), D(2026, 12, 31), []).ShouldBe((D(2026, 1, 1), D(2026, 12, 31)));
    }

    [Fact]
    public void A_gap_in_the_middle_is_found_with_its_first_and_last_day()
    {
        FinancialCalendar.FirstGap(D(2026, 1, 1), D(2026, 12, 31), [(D(2026, 1, 1), D(2026, 5, 31)), (D(2026, 6, 10), D(2026, 12, 31))]).ShouldBe((D(2026, 6, 1), D(2026, 6, 9)));
    }

    [Fact]
    public void A_single_missing_day_is_a_gap()
    {
        FinancialCalendar.FirstGap(D(2026, 1, 1), D(2026, 12, 31), [(D(2026, 1, 1), D(2026, 6, 14)), (D(2026, 6, 16), D(2026, 12, 31))]).ShouldBe((D(2026, 6, 15), D(2026, 6, 15)));
    }

    [Fact]
    public void A_gap_before_the_first_period_and_one_after_the_last_are_found()
    {
        FinancialCalendar.FirstGap(D(2026, 1, 1), D(2026, 12, 31), [(D(2026, 1, 5), D(2026, 12, 31))]).ShouldBe((D(2026, 1, 1), D(2026, 1, 4)));
        FinancialCalendar.FirstGap(D(2026, 1, 1), D(2026, 12, 31), [(D(2026, 1, 1), D(2026, 12, 20))]).ShouldBe((D(2026, 12, 21), D(2026, 12, 31)));
    }

    [Fact]
    public void Only_the_first_of_several_gaps_is_named()
    {
        FinancialCalendar.FirstGap(D(2026, 1, 1), D(2026, 12, 31), [(D(2026, 2, 1), D(2026, 3, 31)), (D(2026, 6, 1), D(2026, 12, 31))]).ShouldBe((D(2026, 1, 1), D(2026, 1, 31)));
    }

    [Fact]
    public void A_period_that_runs_past_the_end_of_the_calendar_covers_to_the_end_of_the_year()
    {
        FinancialCalendar.FirstGap(D(9999, 1, 1), DateOnly.MaxValue, [(D(9999, 1, 1), DateOnly.MaxValue)]).ShouldBeNull();
    }

    // ---- today ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Today_is_the_date_in_utc_until_the_company_has_a_time_zone()
    {
        var late = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero);

        FinancialCalendar.Today(null, late).ShouldBe(D(2026, 12, 31));
        FinancialCalendar.Today("", late).ShouldBe(D(2026, 12, 31));
        FinancialCalendar.Today("   ", late).ShouldBe(D(2026, 12, 31));
    }

    [Fact]
    public void Today_in_a_time_zone_ahead_of_utc_is_already_tomorrow_and_in_one_behind_it_is_still_yesterday()
    {
        var late = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero);
        var early = new DateTimeOffset(2027, 1, 1, 0, 30, 0, TimeSpan.Zero);

        FinancialCalendar.Today("Asia/Dubai", late).ShouldBe(D(2027, 1, 1), "Dubai is four hours ahead, so it is the next day there");
        FinancialCalendar.Today("America/New_York", early).ShouldBe(D(2026, 12, 31), "New York is five hours behind, so it is still the day before");
        FinancialCalendar.Today("UTC", late).ShouldBe(D(2026, 12, 31));
    }

    [Fact]
    public void A_time_zone_the_host_does_not_know_is_treated_as_none_and_never_as_a_failure()
    {
        var late = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero);

        FinancialCalendar.Today("Mars/Olympus_Mons", late).ShouldBe(D(2026, 12, 31));
        FinancialCalendar.Today("../../etc/passwd", late).ShouldBe(D(2026, 12, 31));
    }
}
