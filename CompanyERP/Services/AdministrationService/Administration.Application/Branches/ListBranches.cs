using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Paging;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Branches;

/// <summary>
/// A page of the branches of the working company that the caller may see (see <see cref="BranchVisibility"/>), by state, optionally narrowed by a search over
/// the code, name, email and city. <c>sortBy</c> is one of a fixed list of columns; anything else is the default sort, never an error.
/// </summary>
public sealed record ListBranchesQuery(PageRequest Page, string? Status) : IQuery<PagedResult<BranchSummary>>;

internal sealed class ListBranchesHandler(IAdministrationDb db, ICallerSecurity caller, IOrgContext org) : IHandler<ListBranchesQuery, PagedResult<BranchSummary>>
{
    public async Task<Result<PagedResult<BranchSummary>>> HandleAsync(ListBranchesQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return CommonErrors.NotSignedIn;
        }

        if (org.Kind != OrgScopeKind.Scoped || org.CompanyId is not { } companyId)
        {
            return BranchErrors.CompanyRequired;
        }

        var status = StatusFilters.Of(query.Status);

        // The working company's branches, and only that: the company filter is on, and the company is named here as well.
        IQueryable<Branch> branches = (status == StatusFilter.Deleted ? db.BranchesIncludingDeleted().Where(branch => branch.IsDeleted) : db.Branches)
            .AsNoTracking()
            .Where(branch => branch.CompanyId == companyId);

        branches = status switch
        {
            StatusFilter.Active => branches.Where(branch => branch.IsActive),
            StatusFilter.Inactive => branches.Where(branch => !branch.IsActive),
            _ => branches,
        };

        branches = branches.VisibleTo(snapshot, companyId);

        if (ListSupport.SearchTerm(query.Page.Search) is { } term)
        {
            var pattern = ListSupport.ContainsPattern(term);
            branches = branches.Where(branch =>
                EF.Functions.Like(SqlText.Lower(branch.Code), pattern, ListSupport.LikeEscape)
                || EF.Functions.Like(SqlText.Lower(branch.Name), pattern, ListSupport.LikeEscape)
                || (branch.Email != null && EF.Functions.Like(SqlText.Lower(branch.Email), pattern, ListSupport.LikeEscape))
                || (branch.City != null && EF.Functions.Like(SqlText.Lower(branch.City), pattern, ListSupport.LikeEscape)));
        }

        return await ListSupport.PageAsync(Order(branches, query.Page).Select(BranchMapping.SummaryOf), query.Page, cancellationToken);
    }

    private static IOrderedQueryable<Branch> Order(IQueryable<Branch> branches, PageRequest page)
    {
        var descending = page.SortDirection == SortDirection.Desc;

        return ListSupport.SortKey(page.SortBy) switch
        {
            "code" => branches.OrderedBy(branch => branch.NormalizedCode, descending),
            "city" => branches.OrderedBy(branch => SqlText.Lower(branch.City ?? string.Empty), descending),
            "isactive" => branches.OrderedBy(branch => branch.IsActive, descending),
            "createdat" => branches.OrderedBy(branch => branch.CreatedAt, descending),
            "deletedat" => branches.OrderedBy(branch => branch.DeletedAt, descending),
            _ => branches.OrderedBy(branch => SqlText.Lower(branch.Name), descending),
        };
    }
}
