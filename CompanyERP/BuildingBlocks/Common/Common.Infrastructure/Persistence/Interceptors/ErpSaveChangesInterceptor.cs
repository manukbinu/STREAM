using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CompanyERP.Common.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Runs on every save of an <see cref="ErpDbContext"/>, before anything reaches the database, and does three things in a fixed
/// order so the result is deterministic:
/// <list type="number">
/// <item><b>Write guard</b>: a company-scoped row is stamped with, and may not leave, the active company and branch.</item>
/// <item><b>Audit stamping</b>: created/modified/deleted who and when; a delete becomes a soft delete; a restore is noticed.</item>
/// <item><b>Activity capture</b>: each audited change becomes an activity event, written to the outbox <em>in the same save</em>,
/// so the change and its record commit together or not at all.</item>
/// </list>
/// The interceptor is scoped: it reads the signed-in user, the organizational context and the request facts of its own scope.
/// </summary>
public sealed class ErpSaveChangesInterceptor(
    ICurrentUser currentUser,
    IOrgContext orgContext,
    IRequestInfo requestInfo,
    TimeProvider timeProvider,
    PersistenceSettings settings)
    : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Process(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Process(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Process(DbContext? context)
    {
        if (context is not ErpDbContext erpContext)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();

        var now = timeProvider.GetUtcNow();
        var userId = currentUser.UserId ?? SystemIdentity.SystemUserId;

        var changes = new List<TrackedChange>();
        var entries = context.ChangeTracker
            .Entries<AuditableEntity>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        foreach (var entry in entries)
        {
            OrgWriteGuard.Enforce(entry, orgContext);

            var kind = AuditStamper.Stamp(entry, userId, now);
            if (kind != ChangeKind.None)
            {
                changes.Add(new TrackedChange(entry, kind));
            }
        }

        if (erpContext.CapturesActivity && changes.Count > 0)
        {
            var factory = new ActivityEventFactory(currentUser, orgContext, requestInfo, settings);
            new ActivityCapturer(factory).Capture(context, changes, userId, now);
        }
    }
}

internal enum ChangeKind
{
    None = 0,
    Create,
    Update,
    Delete,
    Restore,
}

internal readonly record struct TrackedChange(EntityEntry<AuditableEntity> Entry, ChangeKind Kind);
