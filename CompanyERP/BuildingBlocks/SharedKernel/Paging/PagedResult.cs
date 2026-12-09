namespace CompanyERP.SharedKernel.Paging;

/// <summary>One page of a list plus the paging metadata the client needs to render a paginator.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalCount)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPrevious => Page > 1;

    public bool HasNext => Page < TotalPages;

    public PagedResult<TOut> Map<TOut>(Func<T, TOut> map) =>
        new([.. Items.Select(map)], Page, PageSize, TotalCount);
}

/// <summary>Factory for <see cref="PagedResult{T}"/> (kept off the generic type so callers can rely on type inference).</summary>
public static class PagedResult
{
    public static PagedResult<T> Create<T>(IReadOnlyList<T> items, PageRequest request, long totalCount) =>
        new(items, request.NormalizedPage, request.NormalizedPageSize, totalCount);
}
