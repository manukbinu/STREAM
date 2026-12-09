namespace CompanyERP.Administration.Domain.Financial;

/// <summary>
/// The arithmetic of calendar dates a financial year and its periods share, as pure functions: whether two spans of days overlap, whether periods cover a
/// year, and what "today" is for a company. Dates are calendar dates (<see cref="DateOnly"/>), so none of it involves a time zone, except finding "today".
/// </summary>
public static class FinancialCalendar
{
    /// <summary>Whether two spans share at least one day. Both ends are inside a span: a period that ends on 31 December and one that starts on 31 December overlap.</summary>
    public static bool Overlaps(DateOnly startA, DateOnly endA, DateOnly startB, DateOnly endB) => startA <= endB && startB <= endA;

    /// <summary>
    /// The first run of days of a year that no period covers, or null when the periods cover it from its first day to its last. The periods may come in any
    /// order, and may touch (one ends on the day before the next starts) or even overlap; only whether every day is covered matters.
    /// </summary>
    public static (DateOnly From, DateOnly To)? FirstGap(DateOnly yearStart, DateOnly yearEnd, IEnumerable<(DateOnly Start, DateOnly End)> periods)
    {
        var next = yearStart;

        foreach (var (start, end) in periods.OrderBy(period => period.Start).ThenBy(period => period.End))
        {
            if (end < next)
            {
                continue;
            }

            if (start > next)
            {
                return (next, start.AddDays(-1));
            }

            if (end >= yearEnd)
            {
                return null;
            }

            next = end.AddDays(1);
        }

        return next <= yearEnd ? (next, yearEnd) : null;
    }

    /// <summary>
    /// The day it is for a company right now: the date in the company's time zone (an IANA identifier), or in UTC while it has none or the host does not know it.
    /// A transaction's date is compared with a period's calendar dates directly, so this is the only place a time zone matters: it decides which period is "today's".
    /// </summary>
    public static DateOnly Today(string? timeZoneId, DateTimeOffset utcNow)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
                return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, zone).DateTime);
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // An identifier this host does not know is treated as no time zone at all, never as a failure of the request.
            }
        }

        return DateOnly.FromDateTime(utcNow.UtcDateTime);
    }
}
