using CompanyERP.Administration.Domain.Financial;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;

namespace CompanyERP.Administration.Tests.Support;

/// <summary>Builds financial years and periods in the states a test needs, through the entities' own methods, naming the ids the database would give them.</summary>
internal static class Calendars
{
    public static readonly DateTimeOffset At = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    public static readonly StatusChange Change = new(At, 7, "Ada Lovelace");

    public static T WithId<T>(this T entity, long id)
        where T : Entity
    {
        typeof(Entity).GetProperty(nameof(Entity.Id))!.SetValue(entity, id);
        return entity;
    }

    public static T InCompany<T>(this T entity, long companyId)
        where T : CompanyEntity
    {
        typeof(CompanyEntity).GetProperty(nameof(CompanyEntity.CompanyId))!.SetValue(entity, companyId);
        return entity;
    }

    public static T WithCompany<T>(this T entity, long companyId)
        where T : CompanyEntity => entity.InCompany(companyId);

    public static DateOnly D(int year, int month, int day) => new(year, month, day);

    /// <summary>A Draft year with its id (1000) and no periods.</summary>
    public static FinancialYear Year(string code = "FY2026", string name = "2026", DateOnly? start = null, DateOnly? end = null, bool active = true) =>
        FinancialYear.Create(new FinancialYearProfile(code, name, start ?? D(2026, 1, 1), end ?? D(2026, 12, 31)), active).WithId(1000);

    /// <summary>The Draft periods the generator makes for a year, numbered ids from 2001 up.</summary>
    public static List<FinancialPeriod> PeriodsOf(FinancialYear year, PeriodPattern pattern = PeriodPattern.Monthly)
    {
        var periods = new List<FinancialPeriod>();
        foreach (var generated in PeriodGenerator.Generate(year.StartDate, year.EndDate, pattern))
        {
            var made = FinancialPeriod.Create(year, new FinancialPeriodProfile(generated.SequenceNumber, generated.Code, generated.Name, generated.StartDate, generated.EndDate));
            periods.Add(made.Value.WithId(2000 + generated.SequenceNumber));
        }

        return periods;
    }

    /// <summary>One Draft period with the days it is given, in a year (id 1000 unless the year has one).</summary>
    public static FinancialPeriod Period(FinancialYear year, int number, DateOnly start, DateOnly end, string? code = null) =>
        FinancialPeriod.Create(year, new FinancialPeriodProfile(number, code ?? $"P{number}", $"Period {number}", start, end)).Value.WithId(2000 + number);

    /// <summary>A year of 2026 and its twelve monthly periods, all Draft. Nothing they raise is left behind.</summary>
    public static (FinancialYear Year, List<FinancialPeriod> Periods) Draft()
    {
        var year = Year();
        return (year, PeriodsOf(year));
    }

    /// <summary>The year Open, and (when asked) its periods Open as well.</summary>
    public static (FinancialYear Year, List<FinancialPeriod> Periods) Opened(bool openPeriods = true)
    {
        var (year, periods) = Draft();
        year.Open(Change, periods).IsSuccess.ShouldBeTrue();

        if (openPeriods)
        {
            foreach (var period in periods)
            {
                period.Open(Change, year).IsSuccess.ShouldBeTrue();
            }
        }

        Forget(year, periods);
        return (year, periods);
    }

    /// <summary>The year Open and every period Closed.</summary>
    public static (FinancialYear Year, List<FinancialPeriod> Periods) AllPeriodsClosed()
    {
        var (year, periods) = Opened();
        foreach (var period in periods)
        {
            period.Close(Change).IsSuccess.ShouldBeTrue();
        }

        Forget(year, periods);
        return (year, periods);
    }

    /// <summary>The year Closed, every period Closed.</summary>
    public static (FinancialYear Year, List<FinancialPeriod> Periods) ClosedYear()
    {
        var (year, periods) = AllPeriodsClosed();
        year.Close(Change, periods).IsSuccess.ShouldBeTrue();
        Forget(year, periods);
        return (year, periods);
    }

    /// <summary>The year Locked, and with it every period.</summary>
    public static (FinancialYear Year, List<FinancialPeriod> Periods) LockedYear()
    {
        var (year, periods) = ClosedYear();
        year.Lock(Change, periods).IsSuccess.ShouldBeTrue();
        Forget(year, periods);
        return (year, periods);
    }

    /// <summary>Throws away what the entities raised while they were being put in a state, so a test sees only what it does next.</summary>
    public static void Forget(FinancialYear year, IEnumerable<FinancialPeriod> periods)
    {
        year.TakeRaisedActivities();
        foreach (var period in periods)
        {
            period.TakeRaisedActivities();
        }
    }

    public static StatusChange By(long user, string name, int minutes = 0) => new(At.AddMinutes(minutes), user, name);
}
