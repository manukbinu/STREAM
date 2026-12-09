using System.Globalization;

namespace CompanyERP.Administration.Domain.Financial;

/// <summary>How the periods of a new financial year are made for it.</summary>
public enum PeriodPattern
{
    /// <summary>One period for every month, which is the default.</summary>
    Monthly = 0,

    /// <summary>One period for every three months.</summary>
    Quarterly = 1,

    /// <summary>None: the periods are added by hand.</summary>
    None = 2,
}

/// <summary>A period the generator proposes for a year. It is a plain description; the handler makes the entity from it.</summary>
public readonly record struct GeneratedPeriod(int SequenceNumber, string Code, string Name, DateOnly StartDate, DateOnly EndDate);

/// <summary>
/// Makes the periods of a financial year: from the year's first day, in whole months (one, or three for a quarter), the last one ending on the year's last
/// day. Pure: the same dates and pattern always give the same periods, so the awkward years (one that starts in the middle of a month, a leap year, one a few
/// days longer than twelve months, one a single month long) are proved once, in a unit test, and not discovered by a person.
/// <para>
/// Each period starts on the same day of the month as the year does (or on the last day of a month that is shorter), and ends the day before the next one
/// starts, so the periods touch, never overlap and leave no gap. Whatever is left of the year after the last whole step is part of the last period (a 53-week
/// year ends in a period of five weeks, not in a stub), and a year shorter than one step is one period. A period is named after the month it starts in
/// (<c>2026-12</c>, "December 2026") or, for a quarter, the calendar quarter it starts in (<c>2026-Q4</c>, "Quarter 4 2026").
/// </para>
/// </summary>
public static class PeriodGenerator
{
    /// <summary>
    /// The most periods a year may be made with. A year of twelve months has twelve; ten years of months is already far beyond any real calendar, and a year
    /// made by mistake of fifty or five thousand must not produce thousands of rows.
    /// </summary>
    public const int MaxPeriods = 120;

    /// <summary>Reads a pattern as a form sends it (not case-sensitive). Nothing at all is the default, monthly.</summary>
    public static bool TryParse(string? value, out PeriodPattern pattern)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "" or "monthly":
                pattern = PeriodPattern.Monthly;
                return true;
            case "quarterly":
                pattern = PeriodPattern.Quarterly;
                return true;
            case "none":
                pattern = PeriodPattern.None;
                return true;
            default:
                pattern = PeriodPattern.Monthly;
                return false;
        }
    }

    /// <summary>
    /// The periods of a year. At most <see cref="MaxPeriods"/> + 1 are made, so a year that would have more is recognised by the count alone and the work stays
    /// small however long the dates say it is.
    /// </summary>
    public static IReadOnlyList<GeneratedPeriod> Generate(DateOnly yearStart, DateOnly yearEnd, PeriodPattern pattern)
    {
        if (pattern == PeriodPattern.None || yearEnd < yearStart)
        {
            return [];
        }

        var step = pattern == PeriodPattern.Monthly ? 1 : 3;

        // How many whole steps fit in the year: the last day of step n is the day before step n + 1 would start. Counted up to one more than the most there may be.
        var whole = 0;
        while (whole <= MaxPeriods && EndOfStep(yearStart, step, whole + 1) is { } end && end <= yearEnd)
        {
            whole++;
        }

        // A year shorter than one step is one period; otherwise the whole steps, the last one stretched to the end of the year.
        var count = Math.Max(whole, 1);
        var periods = new List<GeneratedPeriod>(count);
        for (var number = 1; number <= count; number++)
        {
            var start = yearStart.AddMonths(step * (number - 1));
            var last = number == count;
            var end = last ? yearEnd : yearStart.AddMonths(step * number).AddDays(-1);

            periods.Add(new GeneratedPeriod(number, CodeOf(start, pattern), NameOf(start, pattern), start, end));
        }

        return periods;
    }

    /// <summary>Whether a year with these dates would be made more periods than the most there may be.</summary>
    public static bool IsTooMany(DateOnly yearStart, DateOnly yearEnd, PeriodPattern pattern) => Generate(yearStart, yearEnd, pattern).Count > MaxPeriods;

    private static DateOnly? EndOfStep(DateOnly yearStart, int step, int number)
    {
        // A year that runs to the last day the calendar has cannot be stepped past it.
        try
        {
            return yearStart.AddMonths(step * number).AddDays(-1);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static string CodeOf(DateOnly start, PeriodPattern pattern) => pattern == PeriodPattern.Monthly
        ? $"{start.Year.ToString("0000", CultureInfo.InvariantCulture)}-{start.Month.ToString("00", CultureInfo.InvariantCulture)}"
        : $"{start.Year.ToString("0000", CultureInfo.InvariantCulture)}-Q{QuarterOf(start).ToString(CultureInfo.InvariantCulture)}";

    private static string NameOf(DateOnly start, PeriodPattern pattern) => pattern == PeriodPattern.Monthly
        ? $"{CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(start.Month)} {start.Year.ToString(CultureInfo.InvariantCulture)}"
        : $"Quarter {QuarterOf(start).ToString(CultureInfo.InvariantCulture)} {start.Year.ToString(CultureInfo.InvariantCulture)}";

    private static int QuarterOf(DateOnly date) => ((date.Month - 1) / 3) + 1;
}
