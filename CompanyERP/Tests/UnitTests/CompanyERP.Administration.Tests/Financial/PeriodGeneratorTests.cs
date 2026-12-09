using CompanyERP.Administration.Domain.Financial;
using static CompanyERP.Administration.Tests.Support.Calendars;

namespace CompanyERP.Administration.Tests.Financial;

/// <summary>
/// The periods a new year is made with: from the year's first day, in whole months (or quarters), the last one ending on the year's last day. The awkward years are what
/// this is for: one that starts in the middle of a month, a leap year, one a few days longer than twelve months, one a single month long.
/// </summary>
public sealed class PeriodGeneratorTests
{
    private static IReadOnlyList<GeneratedPeriod> Make(DateOnly start, DateOnly end, PeriodPattern pattern = PeriodPattern.Monthly) => PeriodGenerator.Generate(start, end, pattern);

    /// <summary>What every year must satisfy: the periods start on the year's first day, end on its last, touch and never overlap, are numbered from 1, and have codes of their own.</summary>
    private static void ShouldTileTheYear(IReadOnlyList<GeneratedPeriod> periods, DateOnly start, DateOnly end)
    {
        periods.ShouldNotBeEmpty();
        periods[0].StartDate.ShouldBe(start);
        periods[^1].EndDate.ShouldBe(end);

        for (var index = 0; index < periods.Count; index++)
        {
            periods[index].SequenceNumber.ShouldBe(index + 1);
            periods[index].EndDate.ShouldBeGreaterThanOrEqualTo(periods[index].StartDate);

            if (index > 0)
            {
                periods[index].StartDate.ShouldBe(periods[index - 1].EndDate.AddDays(1), $"period {index + 1} starts the day after period {index} ends");
            }
        }

        periods.Select(period => period.Code).Distinct().Count().ShouldBe(periods.Count, "no two periods share a code");
        periods.Select(period => period.Name).Distinct().Count().ShouldBe(periods.Count, "no two periods share a name");
    }

    // ---- the ordinary year ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_calendar_year_has_twelve_monthly_periods_named_after_their_months()
    {
        var periods = Make(D(2026, 1, 1), D(2026, 12, 31));

        periods.Count.ShouldBe(12);
        ShouldTileTheYear(periods, D(2026, 1, 1), D(2026, 12, 31));
        periods[0].ShouldBe(new GeneratedPeriod(1, "2026-01", "January 2026", D(2026, 1, 1), D(2026, 1, 31)));
        periods[1].ShouldBe(new GeneratedPeriod(2, "2026-02", "February 2026", D(2026, 2, 1), D(2026, 2, 28)));
        periods[11].ShouldBe(new GeneratedPeriod(12, "2026-12", "December 2026", D(2026, 12, 1), D(2026, 12, 31)));
    }

    [Fact]
    public void A_calendar_year_has_four_quarterly_periods_named_after_their_quarters()
    {
        var periods = Make(D(2026, 1, 1), D(2026, 12, 31), PeriodPattern.Quarterly);

        periods.Count.ShouldBe(4);
        ShouldTileTheYear(periods, D(2026, 1, 1), D(2026, 12, 31));
        periods[0].ShouldBe(new GeneratedPeriod(1, "2026-Q1", "Quarter 1 2026", D(2026, 1, 1), D(2026, 3, 31)));
        periods[3].ShouldBe(new GeneratedPeriod(4, "2026-Q4", "Quarter 4 2026", D(2026, 10, 1), D(2026, 12, 31)));
    }

    [Fact]
    public void The_pattern_none_makes_no_periods()
    {
        Make(D(2026, 1, 1), D(2026, 12, 31), PeriodPattern.None).ShouldBeEmpty();
    }

    [Fact]
    public void A_year_that_ends_before_it_starts_makes_none_rather_than_nonsense()
    {
        Make(D(2026, 12, 31), D(2026, 1, 1)).ShouldBeEmpty();
    }

    // ---- the awkward years -----------------------------------------------------------------------------------------------------

    [Fact]
    public void A_fiscal_year_that_starts_in_april_has_periods_named_after_the_month_they_start_in_across_two_calendar_years()
    {
        var periods = Make(D(2026, 4, 1), D(2027, 3, 31));

        periods.Count.ShouldBe(12);
        ShouldTileTheYear(periods, D(2026, 4, 1), D(2027, 3, 31));
        periods[0].Code.ShouldBe("2026-04");
        periods[8].Code.ShouldBe("2026-12");
        periods[9].ShouldBe(new GeneratedPeriod(10, "2027-01", "January 2027", D(2027, 1, 1), D(2027, 1, 31)));
        periods[11].EndDate.ShouldBe(D(2027, 3, 31));
    }

    [Fact]
    public void A_fiscal_year_that_starts_in_april_has_quarters_named_after_the_calendar_quarter_they_start_in()
    {
        var periods = Make(D(2026, 4, 1), D(2027, 3, 31), PeriodPattern.Quarterly);

        ShouldTileTheYear(periods, D(2026, 4, 1), D(2027, 3, 31));
        periods.Select(period => period.Code).ShouldBe(["2026-Q2", "2026-Q3", "2026-Q4", "2027-Q1"]);
        periods.Select(period => period.Name).ShouldBe(["Quarter 2 2026", "Quarter 3 2026", "Quarter 4 2026", "Quarter 1 2027"]);
    }

    [Fact]
    public void A_year_that_starts_in_the_middle_of_a_month_has_periods_that_start_and_end_in_the_middle_of_months()
    {
        var periods = Make(D(2026, 3, 15), D(2027, 3, 14));

        periods.Count.ShouldBe(12);
        ShouldTileTheYear(periods, D(2026, 3, 15), D(2027, 3, 14));
        periods[0].ShouldBe(new GeneratedPeriod(1, "2026-03", "March 2026", D(2026, 3, 15), D(2026, 4, 14)));
        periods[1].StartDate.ShouldBe(D(2026, 4, 15));
        periods[10].ShouldBe(new GeneratedPeriod(11, "2027-01", "January 2027", D(2027, 1, 15), D(2027, 2, 14)));
        periods[11].ShouldBe(new GeneratedPeriod(12, "2027-02", "February 2027", D(2027, 2, 15), D(2027, 3, 14)));
    }

    [Fact]
    public void A_year_that_starts_on_the_last_day_of_a_long_month_keeps_the_day_of_the_month_where_the_month_has_it_and_the_last_day_where_it_does_not()
    {
        var periods = Make(D(2026, 1, 31), D(2027, 1, 30));

        periods.Count.ShouldBe(12);
        ShouldTileTheYear(periods, D(2026, 1, 31), D(2027, 1, 30));
        periods[0].ShouldBe(new GeneratedPeriod(1, "2026-01", "January 2026", D(2026, 1, 31), D(2026, 2, 27)));
        periods[1].ShouldBe(new GeneratedPeriod(2, "2026-02", "February 2026", D(2026, 2, 28), D(2026, 3, 30)));
        periods[2].StartDate.ShouldBe(D(2026, 3, 31), "the 31st again where the month has one: it is counted from the year's first day, not from the day before");
        periods[3].StartDate.ShouldBe(D(2026, 4, 30));
        periods[11].ShouldBe(new GeneratedPeriod(12, "2026-12", "December 2026", D(2026, 12, 31), D(2027, 1, 30)));
    }

    [Fact]
    public void A_leap_year_gives_February_its_twenty_ninth_day()
    {
        var periods = Make(D(2028, 1, 1), D(2028, 12, 31));

        ShouldTileTheYear(periods, D(2028, 1, 1), D(2028, 12, 31));
        periods[1].ShouldBe(new GeneratedPeriod(2, "2028-02", "February 2028", D(2028, 2, 1), D(2028, 2, 29)));
        periods[2].StartDate.ShouldBe(D(2028, 3, 1));
    }

    [Fact]
    public void A_year_that_starts_on_the_leap_day_has_twelve_periods_and_ends_the_day_before_the_next_leap_day_would_be_missed()
    {
        var periods = Make(D(2028, 2, 29), D(2029, 2, 28));

        periods.Count.ShouldBe(12);
        ShouldTileTheYear(periods, D(2028, 2, 29), D(2029, 2, 28));
        periods[0].ShouldBe(new GeneratedPeriod(1, "2028-02", "February 2028", D(2028, 2, 29), D(2028, 3, 28)));
        periods[11].ShouldBe(new GeneratedPeriod(12, "2029-01", "January 2029", D(2029, 1, 29), D(2029, 2, 28)));
    }

    [Fact]
    public void A_year_a_few_days_longer_than_twelve_months_has_twelve_periods_and_the_last_one_takes_the_extra_days()
    {
        // 371 days, a 53-week year: the leftover is part of the last period, not a stub of its own.
        var periods = Make(D(2026, 1, 1), D(2027, 1, 6));

        periods.Count.ShouldBe(12);
        ShouldTileTheYear(periods, D(2026, 1, 1), D(2027, 1, 6));
        periods[10].EndDate.ShouldBe(D(2026, 11, 30));
        periods[11].ShouldBe(new GeneratedPeriod(12, "2026-12", "December 2026", D(2026, 12, 1), D(2027, 1, 6)));
    }

    [Fact]
    public void A_year_a_few_days_shorter_than_twelve_months_has_eleven_periods_and_the_last_one_takes_the_rest()
    {
        // 52 weeks (364 days) from 1 January: ends 30 December, so December does not complete and is folded into November's step.
        var periods = Make(D(2026, 1, 1), D(2026, 12, 30));

        ShouldTileTheYear(periods, D(2026, 1, 1), D(2026, 12, 30));
        periods.Count.ShouldBe(11);
        periods[10].ShouldBe(new GeneratedPeriod(11, "2026-11", "November 2026", D(2026, 11, 1), D(2026, 12, 30)));
    }

    [Fact]
    public void A_year_of_exactly_one_month_is_one_period_and_so_is_one_shorter_than_a_month()
    {
        var month = Make(D(2026, 1, 1), D(2026, 1, 31));
        month.ShouldBe([new GeneratedPeriod(1, "2026-01", "January 2026", D(2026, 1, 1), D(2026, 1, 31))]);

        var days = Make(D(2026, 1, 1), D(2026, 1, 10));
        days.ShouldBe([new GeneratedPeriod(1, "2026-01", "January 2026", D(2026, 1, 1), D(2026, 1, 10))]);
    }

    [Fact]
    public void A_year_shorter_than_a_quarter_is_one_quarterly_period()
    {
        var periods = Make(D(2026, 1, 1), D(2026, 1, 31), PeriodPattern.Quarterly);

        periods.ShouldBe([new GeneratedPeriod(1, "2026-Q1", "Quarter 1 2026", D(2026, 1, 1), D(2026, 1, 31))]);
    }

    [Fact]
    public void A_year_longer_than_four_quarters_folds_what_is_left_into_the_last_quarter()
    {
        // Fourteen months: four whole quarters and two months over, which are part of the fourth.
        var periods = Make(D(2026, 1, 1), D(2027, 2, 28), PeriodPattern.Quarterly);

        ShouldTileTheYear(periods, D(2026, 1, 1), D(2027, 2, 28));
        periods.Count.ShouldBe(4);
        periods[3].StartDate.ShouldBe(D(2026, 10, 1));
        periods[3].EndDate.ShouldBe(D(2027, 2, 28));
    }

    [Fact]
    public void A_year_of_eighteen_months_has_eighteen_monthly_periods()
    {
        var periods = Make(D(2026, 7, 1), D(2027, 12, 31));

        periods.Count.ShouldBe(18);
        ShouldTileTheYear(periods, D(2026, 7, 1), D(2027, 12, 31));
    }

    // ---- every year there is -----------------------------------------------------------------------------------------------

    [Fact]
    public void Whatever_day_a_year_starts_on_and_however_long_it_is_the_periods_tile_it_exactly()
    {
        var checkedYears = 0;

        foreach (var start in Enumerable.Range(0, 800).Select(offset => D(2027, 1, 1).AddDays(offset * 3)))
        {
            foreach (var days in new[] { 27, 28, 29, 30, 31, 32, 59, 89, 90, 91, 92, 120, 181, 364, 365, 366, 371, 400 })
            {
                var end = start.AddDays(days - 1);
                foreach (var pattern in new[] { PeriodPattern.Monthly, PeriodPattern.Quarterly })
                {
                    ShouldTileTheYear(Make(start, end, pattern), start, end);
                    checkedYears++;
                }
            }
        }

        checkedYears.ShouldBeGreaterThan(20_000);
    }

    // ---- the limit -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_year_may_have_up_to_the_most_periods_and_one_more_is_too_many()
    {
        // Ten years of months is the most there may be.
        PeriodGenerator.IsTooMany(D(2026, 1, 1), D(2035, 12, 31), PeriodPattern.Monthly).ShouldBeFalse();
        Make(D(2026, 1, 1), D(2035, 12, 31)).Count.ShouldBe(PeriodGenerator.MaxPeriods);

        PeriodGenerator.IsTooMany(D(2026, 1, 1), D(2036, 1, 30), PeriodPattern.Monthly).ShouldBeFalse("days short of another month are part of the last period");
        PeriodGenerator.IsTooMany(D(2026, 1, 1), D(2036, 1, 31), PeriodPattern.Monthly).ShouldBeTrue("a whole month over is one more period");
        PeriodGenerator.IsTooMany(D(2026, 1, 1), D(2036, 2, 1), PeriodPattern.Monthly).ShouldBeTrue();
        PeriodGenerator.IsTooMany(D(2026, 1, 1), D(2036, 2, 1), PeriodPattern.Quarterly).ShouldBeFalse("the same days are forty quarters");
        PeriodGenerator.IsTooMany(D(2026, 1, 1), D(2036, 2, 1), PeriodPattern.None).ShouldBeFalse();
    }

    [Fact]
    public void A_year_that_runs_to_the_end_of_the_calendar_does_not_make_the_generator_fall_over_or_make_thousands_of_periods()
    {
        var periods = Make(DateOnly.MinValue, DateOnly.MaxValue);

        periods.Count.ShouldBeLessThanOrEqualTo(PeriodGenerator.MaxPeriods + 1, "it stops counting at one more than the most there may be");
        PeriodGenerator.IsTooMany(DateOnly.MinValue, DateOnly.MaxValue, PeriodPattern.Monthly).ShouldBeTrue();
        PeriodGenerator.IsTooMany(D(9999, 1, 1), D(9999, 12, 31), PeriodPattern.Monthly).ShouldBeFalse();

        // The last month of the calendar cannot be stepped past, so the last period takes it: still a year with no gap and no overlap.
        ShouldTileTheYear(Make(D(9999, 1, 1), D(9999, 12, 31)), D(9999, 1, 1), D(9999, 12, 31));
    }

    // ---- the words a form sends --------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null, PeriodPattern.Monthly)]
    [InlineData("", PeriodPattern.Monthly)]
    [InlineData("  ", PeriodPattern.Monthly)]
    [InlineData("monthly", PeriodPattern.Monthly)]
    [InlineData("Monthly", PeriodPattern.Monthly)]
    [InlineData("QUARTERLY", PeriodPattern.Quarterly)]
    [InlineData(" quarterly ", PeriodPattern.Quarterly)]
    [InlineData("none", PeriodPattern.None)]
    [InlineData("None", PeriodPattern.None)]
    public void A_pattern_is_read_as_a_form_sends_it_and_nothing_at_all_is_monthly(string? word, PeriodPattern expected)
    {
        PeriodGenerator.TryParse(word, out var pattern).ShouldBeTrue();
        pattern.ShouldBe(expected);
    }

    [Theory]
    [InlineData("weekly")]
    [InlineData("yearly")]
    [InlineData("0")]
    public void Anything_else_is_not_a_pattern(string word)
    {
        PeriodGenerator.TryParse(word, out _).ShouldBeFalse();
    }
}
