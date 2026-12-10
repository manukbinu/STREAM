using CompanyERP.Audit.Application.Common;
using CompanyERP.Audit.Domain.Activity;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Audit.Application.Querying;

/// <summary>The conditions of a request, written as queries on the log. Each is one that an index of the table can answer, newest first.</summary>
internal static class ActivityQueries
{
    /// <summary>Only the entries the filter lets through: every part that is present must hold.</summary>
    public static IQueryable<ActivityLog> Matching(this IQueryable<ActivityLog> logs, ActivityFilter filter)
    {
        if (filter.UserId is { } userId)
        {
            logs = logs.Where(log => log.UserId == userId);
        }

        if (filter.CompanyId is { } companyId)
        {
            logs = logs.Where(log => log.CompanyId == companyId);
        }

        if (filter.BranchId is { } branchId)
        {
            logs = logs.Where(log => log.BranchId == branchId);
        }

        if (filter.FinancialPeriodId is { } periodId)
        {
            logs = logs.Where(log => log.FinancialPeriodId == periodId);
        }

        if (filter.Module is { } module)
        {
            logs = logs.Where(log => log.ModuleName == module);
        }

        if (filter.Section is { } section)
        {
            logs = logs.Where(log => log.SectionName == section);
        }

        if (filter.ActivityTypes.Count > 0)
        {
            var types = filter.ActivityTypes.ToArray();
            logs = logs.Where(log => types.Contains(log.ActivityType));
        }

        if (filter.Entity is { } entity)
        {
            logs = logs.Where(log => log.EntityName == entity);
        }

        if (filter.RecordId is { } recordId)
        {
            logs = logs.Where(log => log.RecordId == recordId);
        }

        if (filter.SourceService is { } source)
        {
            logs = logs.Where(log => log.SourceService == source);
        }

        if (filter.From is { } from)
        {
            logs = logs.Where(log => log.ActivityDateTime >= from);
        }

        if (filter.Until is { } until)
        {
            logs = filter.UntilIsInclusive
                ? logs.Where(log => log.ActivityDateTime <= until)
                : logs.Where(log => log.ActivityDateTime < until);
        }

        if (filter.SearchPattern is { } pattern)
        {
            logs = logs.Where(log =>
                EF.Functions.Like(SqlText.Lower(log.ActionDescription), pattern, ActivityQueryParser.LikeEscape)
                || (log.Username != null && EF.Functions.Like(SqlText.Lower(log.Username), pattern, ActivityQueryParser.LikeEscape))
                || (log.EntityName != null && EF.Functions.Like(SqlText.Lower(log.EntityName), pattern, ActivityQueryParser.LikeEscape))
                || (log.RecordId != null && EF.Functions.Like(SqlText.Lower(log.RecordId), pattern, ActivityQueryParser.LikeEscape)));
        }

        return logs;
    }

    /// <summary>Entries made before the cursor's entry: earlier, or at the same time with a lower id.</summary>
    public static IQueryable<ActivityLog> OlderThan(this IQueryable<ActivityLog> logs, ActivityCursor cursor)
    {
        var time = cursor.Time;
        var id = cursor.Id;
        return logs.Where(log => log.ActivityDateTime < time || (log.ActivityDateTime == time && log.Id < id));
    }

    /// <summary>Entries made after the cursor's entry: later, or at the same time with a higher id.</summary>
    public static IQueryable<ActivityLog> NewerThan(this IQueryable<ActivityLog> logs, ActivityCursor cursor)
    {
        var time = cursor.Time;
        var id = cursor.Id;
        return logs.Where(log => log.ActivityDateTime > time || (log.ActivityDateTime == time && log.Id > id));
    }

    public static IOrderedQueryable<ActivityLog> NewestFirst(this IQueryable<ActivityLog> logs) =>
        logs.OrderByDescending(log => log.ActivityDateTime).ThenByDescending(log => log.Id);

    public static IOrderedQueryable<ActivityLog> OldestFirst(this IQueryable<ActivityLog> logs) =>
        logs.OrderBy(log => log.ActivityDateTime).ThenBy(log => log.Id);
}

/// <summary>Reads one page of the log, newest first, by keyset: from the cursor and a limit, never by counting.</summary>
internal static class ActivityPaging
{
    public static async Task<ActivityPage> ReadAsync(IQueryable<ActivityLog> visible, ParsedActivityQuery request, CancellationToken cancellationToken)
    {
        var limit = request.Limit;
        var matching = visible.Matching(request.Filter);

        if (request.After is { } after)
        {
            // Towards the present: the nearest newer entries, taken oldest first so "the next ones" are the ones next to the cursor, and turned round for the answer.
            var rows = await matching.NewerThan(after).OldestFirst().Take(limit + 1).SelectRows().ToListAsync(cancellationToken);
            var moreNewer = rows.Count > limit;
            var page = rows.Take(limit).Reverse().ToList();

            // Whatever came before the cursor is older than every entry of this page, and the page that was asked from is where "older" leads back to.
            return new ActivityPage(
                [.. page.Select(row => row.ToItem())],
                OlderCursor: page.Count > 0 ? CursorOf(page[^1]) : after.Encode(),
                NewerCursor: moreNewer ? CursorOf(page[0]) : null);
        }

        if (request.Before is { } before)
        {
            matching = matching.OlderThan(before);
        }

        var older = await matching.NewestFirst().Take(limit + 1).SelectRows().ToListAsync(cancellationToken);
        var moreOlder = older.Count > limit;
        var items = older.Take(limit).ToList();

        // The first page is the newest there is; one that was reached from a cursor has the cursor's own entry (and everything newer) in front of it.
        string? newerCursor = request.Before is null ? null : items.Count > 0 ? CursorOf(items[0]) : request.Before.Value.Encode();

        return new ActivityPage([.. items.Select(row => row.ToItem())], moreOlder ? CursorOf(items[^1]) : null, newerCursor);
    }

    private static string CursorOf(ActivityRow row) => new ActivityCursor(row.ActivityDateTime, row.Id).Encode();
}
