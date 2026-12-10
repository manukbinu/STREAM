using CompanyERP.Audit.Application.Abstractions;
using CompanyERP.Audit.Application.Common;
using CompanyERP.Audit.Domain.Activity;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Audit.Infrastructure.Persistence;

public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options, IOrgContext orgContext)
    : ErpDbContext(options, orgContext), IAuditDb
{
    protected override string Schema => DatabaseSchemas.Activity;

    // The Audit service receives events; it never raises any, so it has no outbox and does not capture its own changes.
    protected override bool HasOutbox => false;

    // The activity log fills its own key (an identity column) so the ingestion SQL can simply omit it. So does the table of source reports.
    protected override bool UsesSequenceIds => false;

    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();

    public DbSet<SourceStatus> SourceStatuses => Set<SourceStatus>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AuditDbContext).Assembly);

        // The text function a search compares with: the database's own lower(), which is built in and so is never created by a migration.
        modelBuilder.HasDbFunction(typeof(SqlText).GetMethod(nameof(SqlText.Lower), [typeof(string)])!).HasName("lower").IsBuiltIn();

        base.OnModelCreating(modelBuilder);
    }
}
