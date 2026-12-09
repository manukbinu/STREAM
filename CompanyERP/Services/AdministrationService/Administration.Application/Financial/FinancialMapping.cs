using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.SharedKernel.Paging;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

internal static class FinancialMapping
{
    /// <summary>The row version is PostgreSQL's <c>xmin</c>: a shadow property of every entity, read by name.</summary>
    public const string VersionProperty = "xmin";

    /// <summary>
    /// The rows of a list of years, read straight from the database: only the columns they show, and the version. The number of periods is not in the query: it is read for the
    /// page afterwards (<see cref="WithPeriodCountsAsync"/>), because a query that lifts the soft-delete filter for one table lifts it for every table of the query, and the
    /// count must not.
    /// </summary>
    public static IQueryable<FinancialYearSummary> YearSummaries(IQueryable<FinancialYear> years) =>
        years.Select(year => new FinancialYearSummary(
            year.Id,
            year.Code,
            year.Name,
            year.StartDate,
            year.EndDate,
            year.Status,
            year.IsActive,
            year.IsDeleted,
            0,
            year.StatusChangedAt,
            year.StatusChangedByName,
            EF.Property<uint>(year, VersionProperty)));

    /// <summary>
    /// The rows with the number of periods each year has: the periods that are not deleted for a year that is not, and the periods that were deleted with it for a year that is
    /// (so the deleted list says how many come back with a year).
    /// </summary>
    public static async Task<PagedResult<FinancialYearSummary>> WithPeriodCountsAsync(IAdministrationDb db, PagedResult<FinancialYearSummary> page, CancellationToken cancellationToken)
    {
        var ids = page.Items.Select(year => year.Id).ToArray();
        if (ids.Length == 0)
        {
            return page;
        }

        var counts = (await db.FinancialPeriodsIncludingDeleted()
                .Where(period => ids.Contains(period.FinancialYearId))
                .GroupBy(period => new { period.FinancialYearId, period.IsDeleted })
                .Select(group => new { group.Key.FinancialYearId, group.Key.IsDeleted, Count = group.Count() })
                .ToListAsync(cancellationToken))
            .ToDictionary(row => (row.FinancialYearId, row.IsDeleted), row => row.Count);

        return page.Map(year => year with { PeriodCount = counts.GetValueOrDefault((year.Id, year.IsDeleted)) });
    }

    /// <summary>The rows of a list of periods, read straight from the database. The code of each period's year is read for the page afterwards (<see cref="WithYearCodesAsync"/>).</summary>
    public static IQueryable<FinancialPeriodSummary> PeriodSummaries(IQueryable<FinancialPeriod> periods) =>
        periods.Select(period => new FinancialPeriodSummary(
            period.Id,
            period.FinancialYearId,
            string.Empty,
            period.SequenceNumber,
            period.Code,
            period.Name,
            period.StartDate,
            period.EndDate,
            period.Status,
            period.IsActive,
            period.IsDeleted,
            period.StatusChangedAt,
            period.StatusChangedByName,
            EF.Property<uint>(period, VersionProperty)));

    /// <summary>The rows with the code of the year each period belongs to, which may be a deleted year: its periods are deleted with it and can still be found.</summary>
    public static async Task<List<FinancialPeriodSummary>> WithYearCodesAsync(IAdministrationDb db, IReadOnlyList<FinancialPeriodSummary> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(period => period.FinancialYearId).Distinct().ToArray();
        var codes = ids.Length == 0
            ? []
            : await db.FinancialYearsIncludingDeleted().Where(year => ids.Contains(year.Id)).Select(year => new { year.Id, year.Code }).ToDictionaryAsync(year => year.Id, year => year.Code, cancellationToken);

        return [.. rows.Select(period => period with { YearCode = codes.GetValueOrDefault(period.FinancialYearId, string.Empty) })];
    }

    /// <summary>The row version the entity has in memory: what it was read at, or what the last save of it gave it.</summary>
    public static uint VersionOf(IAdministrationDb db, object entity) => db.Entry(entity).Property<uint>(VersionProperty).CurrentValue;

    /// <summary>A year as it stands now, with its periods as the database has them (so a change the save made to them is in it).</summary>
    public static async Task<FinancialYearDetail> YearDetailAsync(IAdministrationDb db, FinancialYear year, CancellationToken cancellationToken)
    {
        var periods = await PeriodsOfYearAsync(db, year.Id, year.Code, cancellationToken);
        return YearDetailOf(year, VersionOf(db, year), periods);
    }

    public static FinancialYearDetail YearDetailOf(FinancialYear year, uint version, IReadOnlyList<FinancialPeriodSummary> periods) => new(
        year.Id,
        year.Code,
        year.Name,
        year.StartDate,
        year.EndDate,
        year.Status,
        year.IsActive,
        year.IsDeleted,
        periods.Count,
        year.StatusChangedAt,
        year.StatusChangedByName,
        version,
        periods,
        year.CreatedAt,
        year.ModifiedAt);

    /// <summary>The live periods of a year, in the order of their numbers.</summary>
    public static async Task<List<FinancialPeriodSummary>> PeriodsOfYearAsync(IAdministrationDb db, long yearId, string yearCode, CancellationToken cancellationToken)
    {
        var rows = await PeriodSummaries(db.FinancialPeriods.AsNoTracking().Where(period => period.FinancialYearId == yearId).OrderBy(period => period.SequenceNumber).ThenBy(period => period.Id))
            .ToListAsync(cancellationToken);

        return [.. rows.Select(period => period with { YearCode = yearCode })];
    }

    public static FinancialPeriodDetail PeriodDetailOf(FinancialPeriod period, string yearCode, uint version) => new(
        period.Id,
        period.FinancialYearId,
        yearCode,
        period.SequenceNumber,
        period.Code,
        period.Name,
        period.StartDate,
        period.EndDate,
        period.Status,
        period.IsActive,
        period.IsDeleted,
        period.StatusChangedAt,
        period.StatusChangedByName,
        version,
        period.CreatedAt,
        period.ModifiedAt);

    /// <summary>A period as it stands now. Its year is read for its code, whether or not the year is deleted.</summary>
    public static async Task<FinancialPeriodDetail> PeriodDetailAsync(IAdministrationDb db, FinancialPeriod period, CancellationToken cancellationToken)
    {
        var yearCode = await db.FinancialYearsIncludingDeleted()
            .Where(year => year.Id == period.FinancialYearId)
            .Select(year => year.Code)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        return PeriodDetailOf(period, yearCode, VersionOf(db, period));
    }
}
