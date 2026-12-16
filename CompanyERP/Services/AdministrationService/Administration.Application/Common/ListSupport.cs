using System.Linq.Expressions;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Paging;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Common;

/// <summary>Which records a list shows, by state. <c>All</c> is everything that is not deleted.</summary>
internal enum StatusFilter
{
    All,
    Active,
    Inactive,
    Deleted,
}

internal static class StatusFilters
{
    /// <summary>Nothing, blank and "all" mean everything not deleted. The words are not case-sensitive. Anything else is not a status.</summary>
    public static bool TryParse(string? value, out StatusFilter filter)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "" or "all":
                filter = StatusFilter.All;
                return true;
            case "active":
                filter = StatusFilter.Active;
                return true;
            case "inactive":
                filter = StatusFilter.Inactive;
                return true;
            case "deleted":
                filter = StatusFilter.Deleted;
                return true;
            default:
                filter = StatusFilter.All;
                return false;
        }
    }

    public static StatusFilter Of(string? value) => TryParse(value, out var filter) ? filter : StatusFilter.All;

    /// <summary>The rule a list query's validator applies to its <c>status</c>.</summary>
    public static IRuleBuilderOptions<T, string?> MustBeAStatus<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => TryParse(value, out _)).WithMessage("The status is all, active, inactive or deleted.");
}

internal static class ListSupport
{
    /// <summary>A search term is compared in lower case, and a very long one is cut: nobody searches for more than this.</summary>
    private const int MaxSearchLength = 100;

    /// <summary>The term to look for, lower-cased and trimmed, or null when there is nothing to look for.</summary>
    public static string? SearchTerm(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return null;
        }

        var term = search.Trim().ToLowerInvariant();
        return term.Length <= MaxSearchLength ? term : term[..MaxSearchLength];
    }

    /// <summary>The character that makes <c>%</c>, <c>_</c> and itself ordinary letters in a LIKE pattern.</summary>
    public const string LikeEscape = "\\";

    /// <summary>
    /// The LIKE pattern that finds the term anywhere in a value, with the term's own <c>%</c>, <c>_</c> and backslashes made ordinary letters, so what is typed in
    /// a search box is only ever text. It is compared with a lower-cased column: the term is already lower case.
    /// </summary>
    public static string ContainsPattern(string term) =>
        "%" + term.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal).Replace("%", LikeEscape + "%", StringComparison.Ordinal).Replace("_", LikeEscape + "_", StringComparison.Ordinal) + "%";

    /// <summary>The word a sort column is asked for by: not case-sensitive, and missing is the default.</summary>
    public static string SortKey(string? sortBy) => sortBy?.Trim().ToLowerInvariant() ?? string.Empty;

    /// <summary>
    /// Orders by one column and, whatever it is, then by id: rows that are equal on the column keep one order from page to page, so no row is seen twice
    /// or missed when a list is read a page at a time.
    /// </summary>
    public static IOrderedQueryable<T> OrderedBy<T, TKey>(this IQueryable<T> query, Expression<Func<T, TKey>> key, bool descending)
        where T : Entity =>
        descending
            ? query.OrderByDescending(key).ThenByDescending(entity => entity.Id)
            : query.OrderBy(key).ThenBy(entity => entity.Id);

    /// <summary>
    /// Orders by the moment a record was made (<c>createdAt</c>) or deleted (<c>deletedAt</c>), the newest first when <paramref name="descending"/>: how every list
    /// opens (docs/adr/0062). Records saved together (a file's rows, the twelve periods of a year, the countries a new server starts with) share their moment, so they
    /// keep the order the list is read in (<paramref name="usually"/>, whichever way the moments go) and then their id, so that no row is seen twice or missed when a
    /// list is read a page at a time.
    /// </summary>
    public static IOrderedQueryable<T> OrderedByMoment<T, TMoment, TUsually>(
        this IQueryable<T> query,
        Expression<Func<T, TMoment>> moment,
        Expression<Func<T, TUsually>> usually,
        bool descending)
        where T : Entity =>
        (descending ? query.OrderByDescending(moment) : query.OrderBy(moment)).ThenBy(usually).ThenBy(entity => entity.Id);

    /// <summary>The page the request asked for, with the total number of rows the query would give without paging.</summary>
    public static async Task<PagedResult<T>> PageAsync<T>(IQueryable<T> ordered, PageRequest request, CancellationToken cancellationToken)
    {
        var total = await ordered.LongCountAsync(cancellationToken);
        var items = await ordered.Skip(request.Skip).Take(request.NormalizedPageSize).ToListAsync(cancellationToken);
        return PagedResult.Create(items, request, total);
    }
}
