using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Infrastructure.Persistence;

/// <summary>
/// Administration's database. For now it holds only the platform tables every context gets (the outbox); companies, branches and
/// settings arrive with the Administration module.
/// </summary>
public sealed class AdministrationDbContext(DbContextOptions<AdministrationDbContext> options, IOrgContext orgContext)
    : ErpDbContext(options, orgContext)
{
    protected override string Schema => DatabaseSchemas.Administration;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AdministrationDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
