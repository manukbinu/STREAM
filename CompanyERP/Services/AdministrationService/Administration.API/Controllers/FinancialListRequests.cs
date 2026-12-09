using CompanyERP.SharedKernel.Paging;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>
/// The query string of the list of financial years: the one every list takes (<see cref="ListRequest"/>), and <c>lifecycle</c>, which narrows the list to the years that
/// are Draft, Open, Closed or Locked (not case-sensitive; nothing or "all" is every one).
/// </summary>
public sealed record FinancialYearListRequest(
    int Page = 1,
    int PageSize = PageRequest.DefaultPageSize,
    string? SortBy = null,
    string? SortDirection = null,
    string? Search = null,
    string? Status = null,
    string? Lifecycle = null)
{
    public PageRequest ToPage() => new ListRequest(Page, PageSize, SortBy, SortDirection, Search, Status).ToPage();
}

/// <summary>
/// The query string of the list of financial periods: the one every list takes, <c>lifecycle</c> as for years, and <c>financialYearId</c>, which narrows the list to the
/// periods of one year.
/// </summary>
public sealed record FinancialPeriodListRequest(
    int Page = 1,
    int PageSize = PageRequest.DefaultPageSize,
    string? SortBy = null,
    string? SortDirection = null,
    string? Search = null,
    string? Status = null,
    string? Lifecycle = null,
    long? FinancialYearId = null)
{
    public PageRequest ToPage() => new ListRequest(Page, PageSize, SortBy, SortDirection, Search, Status).ToPage();
}
