using System.Linq.Expressions;
using CompanyERP.SharedKernel.Paging;
using FluentValidation;

namespace CompanyERP.Identity.Application.Shared;

/// <summary>The <c>status</c> filter every list has: everything not deleted, only what is switched on, only what is switched off, or only what was deleted.</summary>
public enum ListStatus
{
    All = 0,
    Active = 1,
    Inactive = 2,
    Deleted = 3,
}

internal static class ListStatuses
{
    /// <summary>Nothing, blank and "all" mean everything not deleted. The words are not case-sensitive. Anything else is not a status.</summary>
    public static bool TryParse(string? value, out ListStatus status)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case null or "" or "all":
                status = ListStatus.All;
                return true;
            case "active":
                status = ListStatus.Active;
                return true;
            case "inactive":
                status = ListStatus.Inactive;
                return true;
            case "deleted":
                status = ListStatus.Deleted;
                return true;
            default:
                status = ListStatus.All;
                return false;
        }
    }

    public static ListStatus Of(string? value) => TryParse(value, out var status) ? status : ListStatus.All;

    /// <summary>The rule a list query's validator applies to its <c>status</c>: an unknown word is a 400 on the field, never a silent "all".</summary>
    public static IRuleBuilderOptions<T, string?> MustBeAStatus<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => TryParse(value, out _)).WithMessage("The status is all, active, inactive or deleted.");
}

/// <summary>
/// The columns a list may be sorted by, by name. A name the list does not know sorts by the default instead of failing, and the name is never part of a query text:
/// it only selects one of the expressions registered here. Every ordering ends with the id, so a page never overlaps the next.
/// </summary>
internal sealed class SortMap<TRow>(string defaultKey, Expression<Func<TRow, long>> idKey)
{
    private readonly Dictionary<string, Func<IQueryable<TRow>, bool, IOrderedQueryable<TRow>>> _orderings = new(StringComparer.OrdinalIgnoreCase);

    public SortMap<TRow> Add<TKey>(string name, Expression<Func<TRow, TKey>> key)
    {
        _orderings[name] = (query, descending) => descending ? query.OrderByDescending(key) : query.OrderBy(key);
        return this;
    }

    public IQueryable<TRow> Apply(IQueryable<TRow> query, string? sortBy, SortDirection direction)
    {
        var key = sortBy is not null && _orderings.ContainsKey(sortBy.Trim()) ? sortBy.Trim() : defaultKey;
        return _orderings[key](query, direction == SortDirection.Desc).ThenBy(idKey);
    }
}

internal static class ListSearch
{
    /// <summary>A search term is compared in lower case, and a very long one is cut: nobody searches for more than this.</summary>
    private const int MaxSearchLength = 100;

    /// <summary>The character that makes <c>%</c>, <c>_</c> and itself ordinary letters in a LIKE pattern.</summary>
    public const string LikeEscape = "\\";

    /// <summary>The text to look for, trimmed and lower-cased; null when there is nothing to look for.</summary>
    public static string? Term(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return null;
        }

        var term = search.Trim().ToLowerInvariant();
        return term.Length <= MaxSearchLength ? term : term[..MaxSearchLength];
    }

    /// <summary>
    /// The LIKE pattern that finds the term anywhere in a value, with the term's own <c>%</c>, <c>_</c> and backslashes made ordinary letters, so what is typed in a search
    /// box is only ever text. It is compared with a lower-cased column: the term is already lower case.
    /// </summary>
    public static string ContainsPattern(string term) =>
        "%" + term.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal).Replace("%", LikeEscape + "%", StringComparison.Ordinal).Replace("_", LikeEscape + "_", StringComparison.Ordinal) + "%";
}
