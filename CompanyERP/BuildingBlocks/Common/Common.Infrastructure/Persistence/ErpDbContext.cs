using System.Linq.Expressions;
using System.Reflection;
using CompanyERP.Common.Application.Persistence;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace CompanyERP.Common.Infrastructure.Persistence;

/// <summary>
/// Base class of every service's DbContext. It applies the platform's conventions to every entity derived from
/// <see cref="AuditableEntity"/>, so no service can forget them:
/// <list type="bullet">
/// <item>the eight audit columns with their exact types, and an <c>xmin</c> concurrency token (stale edits are detected);</item>
/// <item>ids from a per-schema sequence that starts at 1000 and is handed out in blocks;</item>
/// <item>soft-delete, company and branch <b>named</b> query filters;</item>
/// <item>the outbox table, unless a context opts out.</item>
/// </list>
/// A derived context sets its default schema, registers its entities and calls <c>base.OnModelCreating</c> last.
/// </summary>
public abstract class ErpDbContext : DbContext, IUnitOfWork
{
    private static readonly MethodInfo CompanyFilterMethod = typeof(ErpDbContext)
        .GetMethod(nameof(ApplyCompanyFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static readonly MethodInfo BranchFilterMethod = typeof(ErpDbContext)
        .GetMethod(nameof(ApplyBranchFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;

    private readonly IOrgContext _orgContext;

    protected ErpDbContext(DbContextOptions options, IOrgContext orgContext)
        : base(options)
    {
        _orgContext = orgContext;
    }

    /// <summary>The PostgreSQL schema that holds this context's tables and its id sequence.</summary>
    protected abstract string Schema { get; }

    /// <summary>Whether this context has an outbox table (every service that raises activity events does).</summary>
    protected virtual bool HasOutbox => true;

    /// <summary>
    /// Whether ids come from the shared per-schema sequence. A context whose table fills its own key (the activity log uses an
    /// identity column) turns this off.
    /// </summary>
    protected virtual bool UsesSequenceIds => true;

    /// <summary>Whether changes to audited entities are captured as activity events (needs the outbox).</summary>
    internal bool CapturesActivity => HasOutbox;

    public bool HasActiveTransaction => Database.CurrentTransaction is not null;

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
        new EfTransaction(await Database.BeginTransactionAsync(cancellationToken));

    // ---- Read by the company and branch query filters, each time a query runs -------------------------------------------

    private bool OrgBypass => _orgContext.Kind == OrgScopeKind.System;

    // The filter lambdas read every member they mention before translation, even when a branch is short-circuited, so the
    // system scope must not throw here: it returns a value the filter never uses.
    private long FilterCompanyId => _orgContext.Kind switch
    {
        OrgScopeKind.Scoped => _orgContext.CompanyId!.Value,
        OrgScopeKind.System => 0,
        _ => throw new OrgContextNotSetException(),
    };

    private long? FilterBranchId => _orgContext.BranchId;

    // ---- Saving ----------------------------------------------------------------------------------------------------------

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException("The record was changed or deleted by someone else.", exception);
        }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException("The record was changed or deleted by someone else.", exception);
        }
    }

    // ---- Model -----------------------------------------------------------------------------------------------------------

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        if (HasOutbox)
        {
            modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        }

        if (UsesSequenceIds)
        {
            modelBuilder
                .HasSequence<long>(PersistenceConstants.IdSequence, Schema)
                .StartsAt(SystemIdentity.FirstGeneratedId)
                .IncrementsBy(PersistenceConstants.IdBlockSize);
        }

        var auditable = modelBuilder.Model.GetEntityTypes()
            .Where(entityType => typeof(AuditableEntity).IsAssignableFrom(entityType.ClrType))
            .ToList();

        foreach (var entityType in auditable)
        {
            ConfigureAuditable(modelBuilder, entityType);
        }
    }

    private void ConfigureAuditable(ModelBuilder modelBuilder, IMutableEntityType entityType)
    {
        var clrType = entityType.ClrType;
        var builder = modelBuilder.Entity(clrType);

        var id = builder.Property(nameof(Entity.Id)).HasColumnType("bigint").ValueGeneratedOnAdd();
        if (UsesSequenceIds)
        {
            id.UseHiLo(PersistenceConstants.IdSequence, Schema);
        }

        builder.Property(nameof(AuditableEntity.CreatedBy)).HasColumnType("bigint").IsRequired();
        builder.Property(nameof(AuditableEntity.CreatedAt)).HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(nameof(AuditableEntity.ModifiedBy)).HasColumnType("bigint");
        builder.Property(nameof(AuditableEntity.ModifiedAt)).HasColumnType("timestamp with time zone");
        builder.Property(nameof(AuditableEntity.DeletedBy)).HasColumnType("bigint");
        builder.Property(nameof(AuditableEntity.DeletedAt)).HasColumnType("timestamp with time zone");
        builder.Property(nameof(AuditableEntity.IsDeleted)).HasColumnType("boolean").IsRequired().HasDefaultValue(false);

        // PostgreSQL's own row version: a stale update or delete matches no row and is reported as a conflict. It is a system
        // column, so migrations do not create it.
        builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();

        var parameter = Expression.Parameter(clrType, "e");
        var notDeleted = Expression.Lambda(Expression.Not(Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted))), parameter);
        entityType.SetQueryFilter(ErpFilters.SoftDelete, notDeleted);

        if (typeof(ICompanyScoped).IsAssignableFrom(clrType))
        {
            CompanyFilterMethod.MakeGenericMethod(clrType).Invoke(this, [modelBuilder]);
        }

        if (typeof(IBranchScoped).IsAssignableFrom(clrType))
        {
            BranchFilterMethod.MakeGenericMethod(clrType).Invoke(this, [modelBuilder]);
        }
    }

    // These lambdas mention members of the context itself. EF evaluates such members for the context instance that runs the
    // query, which is what makes one cached model serve a different company on every request.
    private void ApplyCompanyFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ICompanyScoped =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(ErpFilters.Company, entity => OrgBypass || entity.CompanyId == FilterCompanyId);

    private void ApplyBranchFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, IBranchScoped =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(
            ErpFilters.Branch,
            entity => OrgBypass || FilterBranchId == null || entity.BranchId == null || entity.BranchId == FilterBranchId);

    private sealed class EfTransaction(IDbContextTransaction transaction) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => transaction.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
