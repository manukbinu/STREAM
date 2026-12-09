using CompanyERP.Audit.Domain.Activity;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Audit.Infrastructure.Persistence;

public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options, IOrgContext orgContext)
    : ErpDbContext(options, orgContext)
{
    protected override string Schema => DatabaseSchemas.Activity;

    // The Audit service receives events; it never raises any, so it has no outbox and does not capture its own changes.
    protected override bool HasOutbox => false;

    // The activity log fills its own key (an identity column) so the ingestion SQL can simply omit it.
    protected override bool UsesSequenceIds => false;

    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AuditDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
