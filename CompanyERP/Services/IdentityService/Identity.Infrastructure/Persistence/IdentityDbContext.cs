using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options, IOrgContext orgContext)
    : ErpDbContext(options, orgContext), IIdentityDb
{
    protected override string Schema => DatabaseSchemas.Identity;

    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);

        base.OnModelCreating(modelBuilder);

        // Inside this schema the "who" columns are real references: created_by, modified_by and deleted_by point at identity.users
        // for every table, the outbox included. (Other services keep them as plain values; no key crosses a service boundary.)
        var auditable = modelBuilder.Model.GetEntityTypes()
            .Where(entityType => typeof(AuditableEntity).IsAssignableFrom(entityType.ClrType))
            .Select(entityType => entityType.ClrType)
            .ToList();

        foreach (var clrType in auditable)
        {
            var entity = modelBuilder.Entity(clrType);

            foreach (var column in new[] { nameof(AuditableEntity.CreatedBy), nameof(AuditableEntity.ModifiedBy), nameof(AuditableEntity.DeletedBy) })
            {
                entity.HasOne(typeof(User)).WithMany().HasForeignKey(column).OnDelete(DeleteBehavior.Restrict);
            }
        }
    }
}
