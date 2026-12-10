using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// Gives a company the financial year it starts with (<see cref="DefaultFinancialYear"/>): the calendar year that holds today, Open, with its twelve monthly periods and
/// the one that holds today Open too, so the header has a year and a period to offer from the first day. It is made with the entities' own methods, so the year and the
/// periods are what a person would have made by hand (a Draft year with its Draft periods, then the year opened, then the current period), and the activity log says it
/// in the same words: created, then opened.
/// <para>
/// Used where a company is made: by <c>CreateCompanyCommand</c>, in the same save as the company, and by the migrator for a company that has no year. The company is named
/// by the year, and the platform lets that through only for a company that is being made in the same save, or to the migrator's stated system scope.
/// </para>
/// </summary>
public static class FirstFinancialYear
{
    /// <summary>
    /// Adds the year and its periods to <paramref name="db"/>; the caller saves.
    /// </summary>
    /// <param name="db">Where they are added.</param>
    /// <param name="companyId">The company they belong to. It must have its id: it has one as soon as it is added to the context.</param>
    /// <param name="today">The day, in UTC, the year is the calendar year of and the period is the month of.</param>
    /// <param name="change">Who opens them, and when.</param>
    public static FinancialYear Add(IAdministrationDb db, long companyId, DateOnly today, StatusChange change)
    {
        var profile = DefaultFinancialYear.ProfileFor(today);
        var year = FinancialYear.CreateFor(companyId, profile);
        db.FinancialYears.Add(year); // it has its id now, which the periods name as theirs for good

        var generated = PeriodGenerator.Generate(profile.StartDate, profile.EndDate, PeriodPattern.Monthly);
        var periods = new List<FinancialPeriod>(generated.Count);
        foreach (var each in generated)
        {
            var period = Made(FinancialPeriod.Create(year, new FinancialPeriodProfile(each.SequenceNumber, each.Code, each.Name, each.StartDate, each.EndDate)));
            db.FinancialPeriods.Add(period);
            periods.Add(period);
        }

        Made(year.Open(change, periods));
        if (DefaultFinancialYear.CurrentOf(generated, today) is { } current)
        {
            // The generator numbers its periods 1 to n, in order.
            Made(periods[current.SequenceNumber - 1].Open(change, year));
        }

        return year;
    }

    // A year of twelve months made from the calendar year always passes the rules of its own life cycle: a refusal here is a bug, never a person's mistake.
    private static void Made(Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"The first financial year of a company was refused: {result.Error.Message}");
        }
    }

    private static T Made<T>(Result<T> result)
    {
        Made((Result)result);
        return result.Value;
    }
}
