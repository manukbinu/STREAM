using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace CompanyERP.Common.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Runs on every save of an <see cref="ErpDbContext"/>, before anything reaches the database, and does four things in a fixed
/// order so the result is deterministic:
/// <list type="number">
/// <item><b>Write guard</b>: a company-scoped row is stamped with, and may not leave, the active company; a branch-scoped row with the
/// selected branch, and a period-scoped one with the selected financial period.</item>
/// <item><b>Audit stamping</b>: created/modified/deleted who and when; a delete becomes a soft delete; a restore is noticed.</item>
/// <item><b>Period guard</b>: a row of a financial period is refused unless the period is open and the row's date lies inside it. The
/// period is read <c>FOR SHARE</c> in the transaction that writes the row, so a close of the period waits for the write.</item>
/// <item><b>Activity capture</b>: each audited change, and each activity an entity raised itself, becomes an activity event, written to the
/// outbox <em>in the same save</em>, so the change and its record commit together or not at all.</item>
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
    // A transaction opened here because the save had none, so the lock on the financial period lasts until the rows are written.
    // Committed when the save succeeds, rolled back when it fails or the guard refuses.
    private (DbContext Context, IDbContextTransaction Transaction)? _owned;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is ErpDbContext context)
        {
            var work = Prepare(context);
            GuardPeriods(context, work.PeriodWrites);
            CaptureOrRelease(context, work);
        }

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is ErpDbContext context)
        {
            var work = Prepare(context);
            await GuardPeriodsAsync(context, work.PeriodWrites, cancellationToken);
            CaptureOrRelease(context, work);
        }

        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (TakeOwned(eventData.Context) is { } transaction)
        {
            using (transaction)
            {
                transaction.Commit();
            }
        }

        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (TakeOwned(eventData.Context) is { } transaction)
        {
            await using (transaction)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }

        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => TakeOwned(eventData.Context)?.Dispose();

    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (TakeOwned(eventData.Context) is { } transaction)
        {
            await transaction.DisposeAsync();
        }
    }

    // ---- The steps --------------------------------------------------------------------------------------------------------

    private PreparedSave Prepare(ErpDbContext context)
    {
        context.ChangeTracker.DetectChanges();

        var now = timeProvider.GetUtcNow();
        var userId = currentUser.UserId ?? SystemIdentity.SystemUserId;

        var changes = new List<TrackedChange>();
        var raising = new List<AuditableEntity>();

        var entries = context.ChangeTracker.Entries<AuditableEntity>().ToList();

        // The companies being made in this very save, found once: the guard asks for each new row whether the company it names is one of them, and asking the tracker every time makes
        // saving many rows slower with every row (the square of their number).
        var companiesMade = entries
            .Where(entry => entry.State == EntityState.Added && entry.Entity is ICompanyRecord)
            .Select(entry => entry.Entity.Id)
            .ToHashSet();

        foreach (var entry in entries)
        {
            if (entry.Entity.HasRaisedActivities)
            {
                raising.Add(entry.Entity);
            }

            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            OrgWriteGuard.Enforce(entry, orgContext, companiesMade);

            var kind = AuditStamper.Stamp(entry, userId, now);
            if (kind != ChangeKind.None)
            {
                changes.Add(new TrackedChange(entry, kind));
            }
        }

        return new PreparedSave(changes, PeriodWriteGuard.Collect(changes), raising, userId, now);
    }

    // If capture fails after the period lock was taken, the transaction opened for it must not outlive the save.
    private void CaptureOrRelease(ErpDbContext context, PreparedSave work)
    {
        try
        {
            Capture(context, work);
        }
        catch
        {
            TakeOwned(context)?.Dispose();
            throw;
        }
    }

    private void Capture(ErpDbContext context, PreparedSave work)
    {
        if (!context.CapturesActivity || (work.Changes.Count == 0 && work.Raising.Count == 0))
        {
            return;
        }

        var factory = new ActivityEventFactory(currentUser, orgContext, requestInfo, settings);
        new ActivityCapturer(factory).Capture(context, work.Changes, work.Raising, work.UserId, work.Now);
    }

    private void GuardPeriods(ErpDbContext context, List<PeriodWrite> writes)
    {
        if (writes.Count == 0)
        {
            return;
        }

        try
        {
            EnsureTransaction(context);

            // Always in the same order, so two saves that name the same periods cannot wait for each other.
            var periods = new Dictionary<long, FinancialPeriodInfo?>();
            foreach (var id in writes.Select(write => write.PeriodId).Distinct().Order())
            {
                periods[id] = FinancialPeriodReader.Find(context, id, lockForShare: true);
            }

            PeriodWriteGuard.Evaluate(writes, periods);
        }
        catch
        {
            TakeOwned(context)?.Dispose();
            throw;
        }
    }

    private async Task GuardPeriodsAsync(ErpDbContext context, List<PeriodWrite> writes, CancellationToken cancellationToken)
    {
        if (writes.Count == 0)
        {
            return;
        }

        try
        {
            await EnsureTransactionAsync(context, cancellationToken);

            var periods = new Dictionary<long, FinancialPeriodInfo?>();
            foreach (var id in writes.Select(write => write.PeriodId).Distinct().Order())
            {
                periods[id] = await FinancialPeriodReader.FindAsync(context, id, lockForShare: true, cancellationToken);
            }

            PeriodWriteGuard.Evaluate(writes, periods);
        }
        catch
        {
            if (TakeOwned(context) is { } transaction)
            {
                await transaction.DisposeAsync();
            }

            throw;
        }
    }

    private void EnsureTransaction(ErpDbContext context)
    {
        if (context.Database.CurrentTransaction is null)
        {
            _owned = (context, context.Database.BeginTransaction());
        }
    }

    private async Task EnsureTransactionAsync(ErpDbContext context, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            _owned = (context, await context.Database.BeginTransactionAsync(cancellationToken));
        }
    }

    private IDbContextTransaction? TakeOwned(DbContext? context)
    {
        if (_owned is not { } owned || !ReferenceEquals(owned.Context, context))
        {
            return null;
        }

        _owned = null;
        return owned.Transaction;
    }

    private sealed record PreparedSave(
        List<TrackedChange> Changes,
        List<PeriodWrite> PeriodWrites,
        List<AuditableEntity> Raising,
        long UserId,
        DateTimeOffset Now);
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
