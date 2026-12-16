using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Companies;

/// <summary>
/// A page of the companies the caller may see (see <see cref="CompanyVisibility"/>), by state, optionally narrowed by a search over the code, name, legal
/// name and email. <c>sortBy</c> is one of a fixed list of columns; anything else is the default sort, never an error.
/// </summary>
public sealed record ListCompaniesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<CompanySummary>>;

internal sealed class ListCompaniesHandler(IAdministrationDb db, ICallerSecurity caller) : IHandler<ListCompaniesQuery, PagedResult<CompanySummary>>
{
    public async Task<Result<PagedResult<CompanySummary>>> HandleAsync(ListCompaniesQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        var status = StatusFilters.Of(query.Status);

        IQueryable<Company> companies = (status == StatusFilter.Deleted ? db.CompaniesIncludingDeleted().Where(company => company.IsDeleted) : db.Companies).AsNoTracking();
        companies = status switch
        {
            StatusFilter.Active => companies.Where(company => company.IsActive),
            StatusFilter.Inactive => companies.Where(company => !company.IsActive),
            _ => companies,
        };

        companies = companies.VisibleTo(snapshot);

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            companies = companies.Where(company =>
                EF.Functions.Like(SqlText.Lower(company.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(company.Name), pattern, ListSupport.LikeEscape)
                || (company.LegalName != null && EF.Functions.Like(SqlText.Lower(company.LegalName), pattern, ListSupport.LikeEscape))
                || (company.Email != null && EF.Functions.Like(SqlText.Lower(company.Email), pattern, ListSupport.LikeEscape)));
        }

        var page = await ListSupport.PageAsync(Order(companies, query.Page).Select(CompanyMapping.SummaryOf), query.Page, cancellationToken);
        return page;
    }

    private static IOrderedQueryable<Company> Order(IQueryable<Company> companies, PageRequest page)
    {
        var descending = page.SortDirection == SortDirection.Desc;

        return ListSupport.SortKey(page.SortBy) switch
        {
            "code" => companies.OrderedBy(company => company.NormalizedCode, descending),
            "legalname" => companies.OrderedBy(company => SqlText.Lower(company.LegalName ?? string.Empty), descending),
            "countrycode" => companies.OrderedBy(company => company.CountryCode ?? string.Empty, descending),
            "isactive" => companies.OrderedBy(company => company.IsActive, descending),
            "createdat" => companies.OrderedBy(company => company.CreatedAt, descending),
            "deletedat" => companies.OrderedBy(company => company.DeletedAt, descending),
            _ => companies.OrderedBy(company => SqlText.Lower(company.Name), descending),
        };
    }
}
