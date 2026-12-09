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
/// <item>for company, branch and financial period scoped entities: the <c>company_id</c>, <c>branch_id</c> and <c>financial_period_id</c>
/// columns (<c>BIGINT NOT NULL</c>, indexed), and composite foreign keys that make "this branch and this period belong to this company" a
/// guarantee of the database;</item>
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

    /// <summary>
    /// The entity whose table the <c>branch_id</c> of branch-scoped rows refers to: Administration's own branches, or another service's replica of them.
    /// A model with a branch-scoped entity and no answer here does not start. Its key <c>(id, company_id)</c> is added for you.
    /// </summary>
    protected virtual Type? BranchEntityType => null;

    /// <summary>
    /// The entity (it implements <see cref="IFinancialPeriodRecord"/>) whose table the <c>financial_period_id</c> of period-scoped rows refers to, and
    /// which the posting checks read: Administration's own periods, or another service's replica of them.
    /// </summary>
    protected virtual Type? FinancialPeriodEntityType => null;

    internal Type? PeriodEntityType => FinancialPeriodEntityType;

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

    private bool FilterAllBranches => _orgContext.Kind == OrgScopeKind.Scoped && _orgContext.BranchAccess is { IsAll: true };

    // The branches a query may see when none is selected. Not stated is refused, not guessed: guessing "all" would leak and guessing "none"
    // would hide the data without saying why. Evaluated even when a branch is selected, so it only complains when it would matter.
    private long[] FilterAssignedBranches
    {
        get
        {
            if (_orgContext.Kind != OrgScopeKind.Scoped || _orgContext.BranchId is not null)
            {
                return [];
            }

            return (_orgContext.BranchAccess
                ?? throw new OrgContextNotSetException("No branch is selected and the branches you may use are not set, so branch data cannot be read.")).ToArray();
        }
    }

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

        ConfigureReferencedTables(modelBuilder);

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
            builder.Property(nameof(ICompanyScoped.CompanyId)).HasColumnType("bigint").IsRequired();
            builder.HasIndex(nameof(ICompanyScoped.CompanyId));
            CompanyFilterMethod.MakeGenericMethod(clrType).Invoke(this, [modelBuilder]);
        }

        if (typeof(IBranchScoped).IsAssignableFrom(clrType))
        {
            builder.Property(nameof(IBranchScoped.BranchId)).HasColumnType("bigint").IsRequired();
            ReferenceScopeTable(modelBuilder, clrType, BranchEntityType, nameof(IBranchScoped.BranchId), "branch", nameof(BranchEntityType));
            BranchFilterMethod.MakeGenericMethod(clrType).Invoke(this, [modelBuilder]);
        }

        // The financial period never filters a read: a document can refer to one in another period. It is where new records go.
        if (typeof(IFinancialPeriodScoped).IsAssignableFrom(clrType))
        {
            builder.Property(nameof(IFinancialPeriodScoped.FinancialPeriodId)).HasColumnType("bigint").IsRequired();
            ReferenceScopeTable(modelBuilder, clrType, FinancialPeriodEntityType, nameof(IFinancialPeriodScoped.FinancialPeriodId), "financial period", nameof(FinancialPeriodEntityType));
        }
    }

    /// <summary>
    /// The tables the scope columns refer to need <c>(id, company_id)</c> as a key, so a foreign key on both columns can say that a row's branch
    /// and period belong to the row's own company. The period table also fixes how its status is stored, because the posting checks read it.
    /// </summary>
    private void ConfigureReferencedTables(ModelBuilder modelBuilder)
    {
        if (BranchEntityType is { } branch)
        {
            RequireCompanyScoped(branch, nameof(BranchEntityType));
            modelBuilder.Entity(branch).HasAlternateKey(nameof(Entity.Id), nameof(ICompanyScoped.CompanyId));
        }

        if (FinancialPeriodEntityType is { } period)
        {
            RequireCompanyScoped(period, nameof(FinancialPeriodEntityType));
            if (!typeof(IFinancialPeriodRecord).IsAssignableFrom(period))
            {
                throw new InvalidOperationException($"{period.Name} is named as the financial period table of {GetType().Name} but does not implement {nameof(IFinancialPeriodRecord)}.");
            }

            var entity = modelBuilder.Entity(period);
            entity.HasAlternateKey(nameof(Entity.Id), nameof(ICompanyScoped.CompanyId));
            entity.Property(nameof(IFinancialPeriodRecord.Status)).HasConversion<string>().HasMaxLength(16).IsRequired();
        }
    }

    private void RequireCompanyScoped(Type table, string member)
    {
        if (!typeof(AuditableEntity).IsAssignableFrom(table) || !typeof(ICompanyScoped).IsAssignableFrom(table))
        {
            throw new InvalidOperationException($"{table.Name}, named by {GetType().Name}.{member}, must be a company-scoped entity (derive from CompanyEntity).");
        }
    }

    private void ReferenceScopeTable(ModelBuilder modelBuilder, Type dependent, Type? principal, string column, string what, string member)
    {
        if (principal is null)
        {
            throw new InvalidOperationException($"{dependent.Name} is {what}-scoped, but {GetType().Name} names no {what} table. Override {member} to say which entity it is.");
        }

        // (column, company_id) -> (id, company_id): the database itself refuses a row whose company, branch and period disagree.
        modelBuilder.Entity(dependent)
            .HasOne(principal)
            .WithMany()
            .HasForeignKey(column, nameof(ICompanyScoped.CompanyId))
            .HasPrincipalKey(nameof(Entity.Id), nameof(ICompanyScoped.CompanyId))
            .OnDelete(DeleteBehavior.Restrict);
    }

    // These lambdas mention members of the context itself. EF evaluates such members for the context instance that runs the
    // query, which is what makes one cached model serve a different company on every request.
    private void ApplyCompanyFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ICompanyScoped =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(ErpFilters.Company, entity => OrgBypass || entity.CompanyId == FilterCompanyId);

    // The selected branch, or with none selected only the branches the user may use. (A user with access to every branch passes the check
    // for every row; a user with none sees nothing.)
    private void ApplyBranchFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, IBranchScoped =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(
            ErpFilters.Branch,
            entity => OrgBypass
                || (FilterBranchId != null
                    ? entity.BranchId == FilterBranchId
                    : FilterAllBranches || FilterAssignedBranches.Contains(entity.BranchId)));

    private sealed class EfTransaction(IDbContextTransaction transaction) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => transaction.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
