using System.Globalization;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Audit.Application.Querying;

/// <summary>
/// What the person asked of the list, as it arrived in the query string: nothing has been judged yet. The same shape serves the list and what one person did
/// (which names the person in the address and so leaves <see cref="UserId"/> alone).
/// </summary>
/// <param name="Limit">Entries per page (50 by default, 200 at most; out of range is brought into range, not refused).</param>
/// <param name="Before">The cursor of the entry to read older entries than.</param>
/// <param name="After">The cursor of the entry to read newer entries than.</param>
/// <param name="ActivityType">One or more activity types; each may also be a comma-separated list.</param>
/// <param name="From">The first day (<c>yyyy-MM-dd</c>, UTC, inclusive) or the first instant (an ISO time).</param>
/// <param name="To">The last day (<c>yyyy-MM-dd</c>, UTC, the whole day) or the last instant (an ISO time, inclusive).</param>
/// <param name="Search">Text to find, in any case, in the description, the person's name, the entity and the record id.</param>
public sealed record ActivityQueryInput(
    int? Limit = null,
    string? Before = null,
    string? After = null,
    long? UserId = null,
    long? CompanyId = null,
    long? BranchId = null,
    long? FinancialPeriodId = null,
    string? Module = null,
    string? Section = null,
    IReadOnlyList<string>? ActivityType = null,
    string? Entity = null,
    string? RecordId = null,
    string? SourceService = null,
    string? From = null,
    string? To = null,
    string? Search = null);

/// <summary>What the list is narrowed to, judged: every part is a value the query can use, or absent. All the parts that are present must hold.</summary>
/// <param name="From">Entries made at or after this instant.</param>
/// <param name="Until">Entries made before this instant (or at it, if <see cref="UntilIsInclusive"/>).</param>
/// <param name="SearchPattern">A LIKE pattern over lower-cased text, with the person's own <c>%</c> and <c>_</c> made ordinary letters.</param>
public sealed record ActivityFilter(
    long? UserId,
    long? CompanyId,
    long? BranchId,
    long? FinancialPeriodId,
    string? Module,
    string? Section,
    IReadOnlyList<string> ActivityTypes,
    string? Entity,
    string? RecordId,
    string? SourceService,
    DateTimeOffset? From,
    DateTimeOffset? Until,
    bool UntilIsInclusive,
    string? SearchPattern);

/// <summary>A request, judged: the narrowing, the page size and where to read from.</summary>
public sealed record ParsedActivityQuery(ActivityFilter Filter, int Limit, ActivityCursor? Before, ActivityCursor? After);

/// <summary>Reads what came in the query string, once, so every endpoint that lists the log means the same by the same words.</summary>
public static class ActivityQueryParser
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    /// <summary>Few people search for more than this, and a longer text only slows the search down.</summary>
    private const int MaxSearchLength = 100;

    private const int MaxActivityTypes = 50;

    public const string BadCursorCode = "activity.bad_cursor";

    /// <summary>The character that makes <c>%</c>, <c>_</c> and itself ordinary letters in a LIKE pattern.</summary>
    public const string LikeEscape = "\\";

    public static Result<ParsedActivityQuery> Parse(ActivityQueryInput input)
    {
        var problems = new Dictionary<string, string[]>();

        var limit = input.Limit is null or < 1 ? DefaultLimit : Math.Min(input.Limit.Value, MaxLimit);

        var before = ReadCursor(input.Before, "before", problems);
        var after = ReadCursor(input.After, "after", problems);
        if (before is not null && after is not null)
        {
            problems["after"] = ["Use either before or after, not both."];
        }

        if (problems.Count > 0)
        {
            return Result.Failure<ParsedActivityQuery>(Error.Validation(BadCursorCode, "The cursor is not valid. Start again from the first page.", problems));
        }

        var types = TypesOf(input.ActivityType);
        if (types.Count > MaxActivityTypes)
        {
            problems["activityType"] = [$"Choose at most {MaxActivityTypes.ToString(CultureInfo.InvariantCulture)} activity types."];
        }

        var from = ReadDate(input.From, isEnd: false, "from", problems);
        var until = ReadDate(input.To, isEnd: true, "to", problems);
        if (from is { } start && until is { } end && (end.Inclusive ? start.Instant > end.Instant : start.Instant >= end.Instant))
        {
            problems["to"] = ["The last day cannot be before the first."];
        }

        if (problems.Count > 0)
        {
            return Result.Failure<ParsedActivityQuery>(Error.Validation(ValidationErrors.Code, "One or more validation errors occurred.", problems));
        }

        var filter = new ActivityFilter(
            Positive(input.UserId),
            Positive(input.CompanyId),
            Positive(input.BranchId),
            Positive(input.FinancialPeriodId),
            Clean(input.Module),
            Clean(input.Section),
            types,
            Clean(input.Entity),
            Clean(input.RecordId),
            Clean(input.SourceService),
            from?.Instant,
            until?.Instant,
            until?.Inclusive ?? false,
            SearchPatternOf(input.Search));

        return new ParsedActivityQuery(filter, limit, before, after);
    }

    private static ActivityCursor? ReadCursor(string? text, string field, Dictionary<string, string[]> problems)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (ActivityCursor.TryParse(text.Trim(), out var cursor))
        {
            return cursor;
        }

        problems[field] = ["This is not a cursor this service gave out."];
        return null;
    }

    /// <summary>An id that is not a positive number matches nothing; it is left out instead (no row has one).</summary>
    private static long? Positive(long? id) => id is > 0 ? id : null;

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static List<string> TypesOf(IReadOnlyList<string>? given) =>
        [.. (given ?? [])
            .SelectMany(entry => entry.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.Ordinal)];

    /// <summary>The text to look for, lower-cased and cut, as a LIKE pattern that finds it anywhere. Null when there is nothing to look for.</summary>
    private static string? SearchPatternOf(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return null;
        }

        var term = search.Trim().ToLowerInvariant();
        term = term.Length <= MaxSearchLength ? term : term[..MaxSearchLength];

        return "%" + term
            .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal) + "%";
    }

    private readonly record struct Bound(DateTimeOffset Instant, bool Inclusive);

    /// <summary>
    /// A date (<c>yyyy-MM-dd</c>) is a whole day of UTC: its first instant when it starts the range, the start of the next day (exclusive) when it ends it, so the last day
    /// counts in full. A full ISO time is that instant, inclusive at both ends.
    /// </summary>
    private static Bound? ReadDate(string? text, bool isEnd, string field, Dictionary<string, string[]> problems)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var value = text.Trim();

        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            // The last day there is has no day after it, and nothing is later: no limit.
            if (isEnd && day == DateOnly.MaxValue)
            {
                return null;
            }

            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            return isEnd ? new Bound(start.AddDays(1), Inclusive: false) : new Bound(start, Inclusive: true);
        }

        if (value.Contains('T', StringComparison.Ordinal)
            && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var instant))
        {
            return new Bound(instant, Inclusive: true);
        }

        problems[field] = ["Use a date as yyyy-MM-dd, or a full ISO time."];
        return null;
    }
}
