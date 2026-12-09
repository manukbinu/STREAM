namespace CompanyERP.SharedKernel.Paging;

public enum SortDirection
{
    Asc = 0,
    Desc = 1,
}

/// <summary>
/// Standard list query: paging, a whitelisted sort column and a free-text search. Every list endpoint accepts it.
/// Out-of-range values are clamped rather than rejected, so a bad query string never produces a 500.
/// </summary>
/// <param name="Page">1-based page number.</param>
/// <param name="PageSize">Rows per page, capped at <see cref="MaxPageSize"/>.</param>
/// <param name="SortBy">Column to sort by. Handlers must map it through a whitelist, never into raw SQL.</param>
/// <param name="SortDirection">Sort direction.</param>
/// <param name="Search">Free-text search term.</param>
public sealed record PageRequest(
    int Page = 1,
    int PageSize = PageRequest.DefaultPageSize,
    string? SortBy = null,
    SortDirection SortDirection = SortDirection.Asc,
    string? Search = null)
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 200;

    public int NormalizedPage => Page < 1 ? 1 : Page;

    public int NormalizedPageSize => PageSize < 1 ? DefaultPageSize : Math.Min(PageSize, MaxPageSize);

    /// <summary>Number of rows to skip for the requested page.</summary>
    public int Skip => (NormalizedPage - 1) * NormalizedPageSize;
}
