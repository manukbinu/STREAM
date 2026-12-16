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
/// A page of the financial years of the working company, by state (<c>status</c>: all, active, inactive, deleted) and by where they are in their life cycle
/// (<c>lifecycle</c>: Draft, Open, Closed, Locked), optionally narrowed by a search over the code and name. <c>sortBy</c> is one of a fixed list of columns; anything
/// else is the default sort (the first day of the year), never an error. Every year of the company is seen by everyone who may see the page.
/// </summary>
public sealed record ListFinancialYearsQuery(PageRequest Page, string? Status, string? Lifecycle) : IQuery<PagedResult<FinancialYearSummary>>;

internal sealed class ListFinancialYearsHandler(IAdministrationDb db, IOrgContext org) : IHandler<ListFinancialYearsQuery, PagedResult<FinancialYearSummary>>
{
    public async Task<Result<PagedResult<FinancialYearSummary>>> HandleAsync(ListFinancialYearsQuery query, CancellationToken cancellationToken)
    {
        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return FinancialErrorsOf.CompanyRequired;
        }

        var status = StatusFilters.Of(query.Status);

        // The working company's years, and only that: the company filter is on, and the company is named here as well.
        IQueryable<FinancialYear> years = (status == StatusFilter.Deleted ? db.FinancialYearsIncludingDeleted().Where(year => year.IsDeleted) : db.FinancialYears)
            .AsNoTracking()
            .Where(year => year.CompanyId == companyId);

        years = status switch
        {
            StatusFilter.Active => years.Where(year => year.IsActive),
            StatusFilter.Inactive => years.Where(year => !year.IsActive),
            _ => years,
        };

        if (LifecycleFilters.Of(query.Lifecycle) is { } lifecycle)
        {
            years = years.Where(year => year.Status == lifecycle);
        }

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            years = years.Where(year =>
                EF.Functions.Like(SqlText.Lower(year.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(year.Name), pattern, ListSupport.LikeEscape));
        }

        var page = await ListSupport.PageAsync(FinancialMapping.YearSummaries(Order(years, query.Page)), query.Page, cancellationToken);
        return await FinancialMapping.WithPeriodCountsAsync(db, page, cancellationToken);
    }

    private IOrderedQueryable<FinancialYear> Order(IQueryable<FinancialYear> years, PageRequest page)
    {
        var descending = page.SortDirection == SortDirection.Desc;

        return ListSupport.SortKey(page.SortBy) switch
        {
            "code" => years.OrderedBy(year => year.NormalizedCode, descending),
            "name" => years.OrderedBy(year => SqlText.Lower(year.Name), descending),
            "enddate" => years.OrderedBy(year => year.EndDate, descending),

            // The life cycle's own order (Draft, Open, Closed, Locked), not the alphabet's.
            "status" => years.OrderedBy(
                year => year.Status == FinancialPeriodStatus.Draft ? 0 : year.Status == FinancialPeriodStatus.Open ? 1 : year.Status == FinancialPeriodStatus.Closed ? 2 : 3,
                descending),
            "isactive" => years.OrderedBy(year => year.IsActive, descending),
            "periodcount" => years.OrderedBy(year => db.FinancialPeriods.Count(period => period.FinancialYearId == year.Id), descending),
            "createdat" => years.OrderedBy(year => year.CreatedAt, descending),
            "deletedat" => years.OrderedBy(year => year.DeletedAt, descending),
            _ => years.OrderedBy(year => year.StartDate, descending),
        };
    }
}
