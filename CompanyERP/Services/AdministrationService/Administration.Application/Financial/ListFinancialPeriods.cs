using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Financial;

/// <summary>
/// A page of the financial periods of the working company, by state (<c>status</c>: all, active, inactive, deleted), by where they are in their life cycle
/// (<c>lifecycle</c>: Draft, Open, Closed, Locked) and, if asked, of one financial year, optionally narrowed by a search over the code, name and year code.
/// <c>sortBy</c> is one of a fixed list of columns; anything else is the default sort (the first day of the period), never an error. (Searching or sorting by the year's code
/// does not see a year that is deleted.)
/// </summary>
public sealed record ListFinancialPeriodsQuery(PageRequest Page, string? Status, string? Lifecycle, long? FinancialYearId) : IQuery<PagedResult<FinancialPeriodSummary>>;

internal sealed class ListFinancialPeriodsHandler(IAdministrationDb db, IOrgContext org) : IHandler<ListFinancialPeriodsQuery, PagedResult<FinancialPeriodSummary>>
{
    public async Task<Result<PagedResult<FinancialPeriodSummary>>> HandleAsync(ListFinancialPeriodsQuery query, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var status = StatusFilters.Of(query.Status);

        IQueryable<FinancialPeriod> periods = (status == StatusFilter.Deleted ? db.FinancialPeriodsIncludingDeleted().Where(period => period.IsDeleted) : db.FinancialPeriods)
            .AsNoTracking()
            .Where(period => period.CompanyId == companyId);

        periods = status switch
        {
            StatusFilter.Active => periods.Where(period => period.IsActive),
            StatusFilter.Inactive => periods.Where(period => !period.IsActive),
            _ => periods,
        };

        if (LifecycleFilters.Of(query.Lifecycle) is { } lifecycle)
        {
            periods = periods.Where(period => period.Status == lifecycle);
        }

        if (query.FinancialYearId is { } yearId)
        {
            periods = periods.Where(period => period.FinancialYearId == yearId);
        }

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            periods = periods.Where(period =>
                EF.Functions.Like(SqlText.Lower(period.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(period.Name), pattern, ListSupport.LikeEscape)
                || db.FinancialYears.Any(year => year.Id == period.FinancialYearId && EF.Functions.Like(SqlText.Lower(year.Code), pattern, ListSupport.LikeEscape)));
        }

        var page = await ListSupport.PageAsync(FinancialMapping.PeriodSummaries(Order(periods, query.Page)), query.Page, cancellationToken);
        return page with { Items = await FinancialMapping.WithYearCodesAsync(db, page.Items, cancellationToken) };
    }

    private IOrderedQueryable<FinancialPeriod> Order(IQueryable<FinancialPeriod> periods, PageRequest page)
    {
        var descending = page.SortDirection == SortDirection.Desc;

        return ListSupport.SortKey(page.SortBy) switch
        {
            "sequencenumber" or "sequence" => periods.OrderedBy(period => period.SequenceNumber, descending),
            "code" => periods.OrderedBy(period => period.NormalizedCode, descending),
            "name" => periods.OrderedBy(period => SqlText.Lower(period.Name), descending),
            "enddate" => periods.OrderedBy(period => period.EndDate, descending),

            // The life cycle's own order (Draft, Open, Closed, Locked), not the alphabet's.
            "status" => periods.OrderedBy(
                period => period.Status == FinancialPeriodStatus.Draft ? 0 : period.Status == FinancialPeriodStatus.Open ? 1 : period.Status == FinancialPeriodStatus.Closed ? 2 : 3,
                descending),
            "isactive" => periods.OrderedBy(period => period.IsActive, descending),
            "yearcode" => periods.OrderedBy(
                period => db.FinancialYears.Where(year => year.Id == period.FinancialYearId).Select(year => year.NormalizedCode).FirstOrDefault() ?? string.Empty,
                descending),

            // A year's periods are made with it, in one save, so they share their moment: they stay in the calendar's order, and the newest year's come first.
            "createdat" => periods.OrderedByMoment(period => period.CreatedAt, period => period.StartDate, descending),
            "deletedat" => periods.OrderedByMoment(period => period.DeletedAt, period => period.StartDate, descending),
            _ => periods.OrderedBy(period => period.StartDate, descending),
        };
    }
}
