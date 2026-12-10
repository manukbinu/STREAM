using CompanyERP.Audit.Application.Abstractions;
using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Audit.Application.Querying;

public static class ActivityErrors
{
    public static readonly Error NotSignedIn = Error.Unauthorized("auth.not_signed_in", "You are not signed in.");

    /// <summary>The same answer for an entry that does not exist and for one the person may not see, so the log never says which.</summary>
    public static readonly Error NotFound = Error.NotFound("activity.not_found", "There is no such entry in the activity log.");

    public static readonly Error NoHistory = Error.NotFound("activity.not_found", "The activity log has nothing about that record.");
}

/// <summary>
/// The activity log, newest first, a page at a time (see <see cref="ActivityPage"/>), narrowed by what the person asked for and limited to what they may see
/// (<see cref="ActivityScopeRule"/>).
/// </summary>
public sealed record ListActivityLogsQuery(ActivityQueryInput Input) : IQuery<ActivityPage>;

internal sealed class ListActivityLogsHandler(IAuditDb db, ICallerSecurity caller) : IHandler<ListActivityLogsQuery, ActivityPage>
{
    public async Task<Result<ActivityPage>> HandleAsync(ListActivityLogsQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return ActivityErrors.NotSignedIn;
        }

        var parsed = ActivityQueryParser.Parse(query.Input);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        var visible = db.ActivityLogs.AsNoTracking().Where(ActivityScopeRule.Visible(snapshot.Scope));
        return await ActivityPaging.ReadAsync(visible, parsed.Value, cancellationToken);
    }
}

/// <summary>What one person did: the entries they made, newest first, a page at a time, narrowed and limited exactly like the whole log. The person is the one in the address.</summary>
public sealed record ListUserActivityQuery(long UserId, ActivityQueryInput Input) : IQuery<ActivityPage>;

internal sealed class ListUserActivityHandler(IAuditDb db, ICallerSecurity caller) : IHandler<ListUserActivityQuery, ActivityPage>
{
    public async Task<Result<ActivityPage>> HandleAsync(ListUserActivityQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return ActivityErrors.NotSignedIn;
        }

        var parsed = ActivityQueryParser.Parse(query.Input with { UserId = query.UserId });
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        var visible = db.ActivityLogs.AsNoTracking().Where(ActivityScopeRule.Visible(snapshot.Scope));
        return await ActivityPaging.ReadAsync(visible, parsed.Value, cancellationToken);
    }
}

/// <summary>One entry in full. An entry the person may not see is not found.</summary>
public sealed record GetActivityLogQuery(long Id) : IQuery<ActivityDetail>;

internal sealed class GetActivityLogHandler(IAuditDb db, ICallerSecurity caller) : IHandler<GetActivityLogQuery, ActivityDetail>
{
    public async Task<Result<ActivityDetail>> HandleAsync(GetActivityLogQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return ActivityErrors.NotSignedIn;
        }

        var log = await db.ActivityLogs.AsNoTracking()
            .Where(ActivityScopeRule.Visible(snapshot.Scope))
            .Where(candidate => candidate.Id == query.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return log is null ? ActivityErrors.NotFound : ActivityRows.ToDetail(log);
    }
}

/// <summary>
/// Everything the log says about one record, oldest first, at most <see cref="Limit"/> entries, each with the properties it changed. The entries the person may not see are
/// left out; a record of which they may see none is not found, whether it has a history or not.
/// </summary>
public sealed record GetRecordHistoryQuery(string Entity, string RecordId) : IQuery<IReadOnlyList<ActivityHistoryItem>>
{
    public const int Limit = 500;
}

internal sealed class GetRecordHistoryHandler(IAuditDb db, ICallerSecurity caller) : IHandler<GetRecordHistoryQuery, IReadOnlyList<ActivityHistoryItem>>
{
    public async Task<Result<IReadOnlyList<ActivityHistoryItem>>> HandleAsync(GetRecordHistoryQuery query, CancellationToken cancellationToken)
    {
        if (caller.Snapshot is not { } snapshot)
        {
            return ActivityErrors.NotSignedIn;
        }

        var entity = query.Entity.Trim();
        var recordId = query.RecordId.Trim();

        var rows = await db.ActivityLogs.AsNoTracking()
            .Where(ActivityScopeRule.Visible(snapshot.Scope))
            .Where(log => log.EntityName == entity && log.RecordId == recordId)
            .OldestFirst()
            .Take(GetRecordHistoryQuery.Limit)
            .SelectHistoryRows()
            .ToListAsync(cancellationToken);

        return rows.Count == 0
            ? ActivityErrors.NoHistory
            : Result.Success<IReadOnlyList<ActivityHistoryItem>>([.. rows.Select(row => row.ToHistoryItem())]);
    }
}
