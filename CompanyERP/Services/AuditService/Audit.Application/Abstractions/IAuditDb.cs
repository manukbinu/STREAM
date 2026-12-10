using CompanyERP.Audit.Domain.Activity;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Audit.Application.Abstractions;

/// <summary>
/// What the Audit service's handlers may read: the activity log and the latest report of every source service. Handlers depend on this interface, not on the
/// DbContext, so the Application layer stays free of the database provider. Nothing here can change the log: it only ever receives events
/// (<see cref="IActivityLogStore"/>), and the database role has no UPDATE or DELETE privilege on it.
/// </summary>
public interface IAuditDb
{
    /// <summary>Every entry of the log. Not filtered by who is asking: the handler applies <see cref="Querying.ActivityScopeRule"/> to everything it returns.</summary>
    DbSet<ActivityLog> ActivityLogs { get; }

    /// <summary>The latest report of each source service.</summary>
    DbSet<SourceStatus> SourceStatuses { get; }
}

/// <summary>What a source service reported, ready to be kept.</summary>
public sealed record NewSourceStatus(string Service, int Pending, int Parked, long OldestPendingSeconds, DateTimeOffset? LastDeliveredAt);

/// <summary>Keeps the latest report of each source service: a new one replaces the one before, and two at once never make two rows.</summary>
public interface ISourceStatusStore
{
    Task UpsertAsync(NewSourceStatus status, CancellationToken cancellationToken);
}
