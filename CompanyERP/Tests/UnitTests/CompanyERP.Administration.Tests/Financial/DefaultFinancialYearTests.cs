using CompanyERP.Administration.Domain.Financial;
using CompanyERP.SharedKernel.Organization;
using static CompanyERP.Administration.Tests.Support.Calendars;

namespace CompanyERP.Administration.Tests.Financial;

/// <summary>
/// The financial year a company starts with: the calendar year that holds today, with the periods every year is made with and the one that holds today picked out.
/// </summary>
public sealed class DefaultFinancialYearTests
{
    [Theory]
    [InlineData(2026, 12, 10)]
    [InlineData(2026, 1, 1)]
    [InlineData(2026, 12, 31)]
    [InlineData(2028, 2, 29)]
    public void The_year_is_the_calendar_year_that_holds_the_day_named_after_it(int year, int month, int day)
    {
        var profile = DefaultFinancialYear.ProfileFor(D(year, month, day));

        profile.Code.ShouldBe($"FY{year}");
        profile.Name.ShouldBe($"Financial year {year}");
        profile.StartDate.ShouldBe(D(year, 1, 1));
        profile.EndDate.ShouldBe(D(year, 12, 31));
    }

    [Fact]
    public void A_year_with_few_digits_is_still_four_wide_so_codes_sort_and_compare()
    {
        DefaultFinancialYear.ProfileFor(D(999, 6, 1)).Code.ShouldBe("FY0999");
    }

    [Fact]
    public void Its_profile_is_one_a_year_accepts_and_opens_with_the_periods_every_year_is_made_with()
    {
        var today = D(2026, 12, 10);
        var profile = DefaultFinancialYear.ProfileFor(today);
        var year = FinancialYear.CreateFor(5, profile);
        var generated = PeriodGenerator.Generate(profile.StartDate, profile.EndDate, PeriodPattern.Monthly);
        var periods = generated
            .Select(each => FinancialPeriod.Create(year.WithId(1), new FinancialPeriodProfile(each.SequenceNumber, each.Code, each.Name, each.StartDate, each.EndDate)).Value)
            .ToList();

        generated.Count.ShouldBe(12);
        year.Open(Change, periods).IsSuccess.ShouldBeTrue("twelve monthly periods cover the calendar year without a gap");
        year.Status.ShouldBe(FinancialPeriodStatus.Open);
    }

    [Theory]
    [InlineData(2026, 1, 1, 1, "2026-01")]
    [InlineData(2026, 2, 28, 2, "2026-02")]
    [InlineData(2026, 12, 10, 12, "2026-12")]
    [InlineData(2026, 12, 31, 12, "2026-12")]
    [InlineData(2028, 2, 29, 2, "2028-02")]
    public void The_current_period_is_the_month_that_holds_the_day(int year, int month, int day, int sequence, string code)
    {
        var today = D(year, month, day);
        var profile = DefaultFinancialYear.ProfileFor(today);
        var periods = PeriodGenerator.Generate(profile.StartDate, profile.EndDate, PeriodPattern.Monthly);

        var current = DefaultFinancialYear.CurrentOf(periods, today).ShouldNotBeNull();

        current.SequenceNumber.ShouldBe(sequence);
        current.Code.ShouldBe(code);
    }

    [Fact]
    public void A_day_outside_every_period_has_no_current_period()
    {
        var periods = PeriodGenerator.Generate(D(2026, 1, 1), D(2026, 12, 31), PeriodPattern.Monthly);

        DefaultFinancialYear.CurrentOf(periods, D(2027, 1, 1)).ShouldBeNull();
        DefaultFinancialYear.CurrentOf([], D(2026, 6, 1)).ShouldBeNull();
    }

    [Fact]
    public void A_year_made_for_a_company_names_it_and_so_do_its_periods_while_a_year_made_by_a_person_names_none()
    {
        var profile = DefaultFinancialYear.ProfileFor(D(2026, 12, 10));

        var named = FinancialYear.CreateFor(42, profile).WithId(9);
        var period = FinancialPeriod.Create(named, new FinancialPeriodProfile(1, "2026-01", "January 2026", D(2026, 1, 1), D(2026, 1, 31))).Value;

        named.CompanyId.ShouldBe(42);
        period.CompanyId.ShouldBe(42, "a period belongs to the company of its year");

        var stamped = FinancialYear.Create(profile).WithId(10);
        var unnamed = FinancialPeriod.Create(stamped, new FinancialPeriodProfile(1, "2026-01", "January 2026", D(2026, 1, 1), D(2026, 1, 31))).Value;

        stamped.CompanyId.ShouldBe(0, "the platform stamps it with the working company when it is saved");
        unnamed.CompanyId.ShouldBe(0);
    }
}
