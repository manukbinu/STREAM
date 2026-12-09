using CompanyERP.SharedKernel.Paging;
using Direction = CompanyERP.SharedKernel.Paging.SortDirection;

namespace CompanyERP.Identity.API.Administration;

/// <summary>
/// The query string every list takes: <c>page</c> (1-based), <c>pageSize</c> (25 by default, 200 at most), <c>sortBy</c>, <c>sortDirection</c> (<c>asc</c> or <c>desc</c>),
/// <c>search</c> and <c>status</c> (<c>all</c>, <c>active</c>, <c>inactive</c> or <c>deleted</c>). A page or size out of range is brought into range, and a column to sort by
/// that the list does not offer is the list's default: neither is an error. The words are not case-sensitive; a status that is none of the four is a 400.
/// </summary>
public sealed record ListRequest(
    int Page = 1,
    int PageSize = PageRequest.DefaultPageSize,
    string? SortBy = null,
    string? SortDirection = null,
    string? Search = null,
    string? Status = null)
{
    public PageRequest ToPage() => new(Page, PageSize, SortBy, ParseDirection(SortDirection), Search);

    private static Direction ParseDirection(string? value) =>
        string.Equals(value?.Trim(), "desc", StringComparison.OrdinalIgnoreCase) ? Direction.Desc : Direction.Asc;
}

/// <summary>The list of people: the standard query string, and <c>roleId</c> to show only the people who hold that role.</summary>
public sealed record UserListRequest(
    int Page = 1,
    int PageSize = PageRequest.DefaultPageSize,
    string? SortBy = null,
    string? SortDirection = null,
    string? Search = null,
    string? Status = null,
    long? RoleId = null)
{
    public ListRequest Standard => new(Page, PageSize, SortBy, SortDirection, Search, Status);
}
