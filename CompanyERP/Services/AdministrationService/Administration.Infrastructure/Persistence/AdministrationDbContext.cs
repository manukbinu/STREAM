using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Preferences;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Infrastructure.Persistence;

/// <summary>
/// Administration's database: the platform tables every context gets (the outbox) and what the service has so far, each person's appearance
/// choices. Companies and branches arrive with the Administration module.
/// </summary>
public sealed class AdministrationDbContext(DbContextOptions<AdministrationDbContext> options, IOrgContext orgContext)
    : ErpDbContext(options, orgContext), IAdministrationDb
{
    protected override string Schema => DatabaseSchemas.Administration;

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AdministrationDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
