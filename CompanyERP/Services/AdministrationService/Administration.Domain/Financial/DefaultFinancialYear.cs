namespace CompanyERP.Administration.Domain.Financial;

/// <summary>
/// The financial year a company starts with, so that the header has a year and a period to offer from the first day: the calendar year that holds today, from
/// 1 January to 31 December, named after it (<c>FY2026</c>, "Financial year 2026"). It is Open, cut into the monthly periods every year is made with by default,
/// and the period that holds today is Open too; the others stay Draft until somebody opens them. Pure: the same day always gives the same year, so the awkward
/// ones (a leap year, a day at either end of the year) are proved once, in a unit test.
/// <para>
/// "Today" is the day in UTC, which is how the platform reads the day until a company has a time zone of its own (docs/adr/0031). It follows the calendar year, which
/// is an assumption about how a company keeps its books and not a rule of the platform: the year is Open, so its days are fixed (only a Draft year is changed or
/// deleted, and years of one company may not overlap), and a company whose year starts in another month has no way to replace it. A month in which the year starts is
/// a setting of the company, which the client has not asked for yet (docs/adr/0036).
/// </para>
/// </summary>
public static class DefaultFinancialYear
{
    /// <summary>What the year of the calendar year that holds <paramref name="today"/> says about itself.</summary>
    public static FinancialYearProfile ProfileFor(DateOnly today) => new(
        $"FY{today.Year:0000}",
        $"Financial year {today.Year:0000}",
        new DateOnly(today.Year, 1, 1),
        new DateOnly(today.Year, 12, 31));

    /// <summary>The period of <paramref name="periods"/> that holds <paramref name="today"/>, which the year opens with; none when the day is outside all of them.</summary>
    public static GeneratedPeriod? CurrentOf(IReadOnlyList<GeneratedPeriod> periods, DateOnly today)
    {
        foreach (var period in periods)
        {
            if (period.StartDate <= today && today <= period.EndDate)
            {
                return period;
            }
        }

        return null;
    }
}
