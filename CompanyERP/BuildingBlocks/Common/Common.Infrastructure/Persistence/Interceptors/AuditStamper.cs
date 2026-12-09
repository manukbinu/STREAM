using CompanyERP.SharedKernel.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CompanyERP.Common.Infrastructure.Persistence.Interceptors;

/// <summary>Fills the audit columns and turns deletes into soft deletes. All times are UTC.</summary>
internal static class AuditStamper
{
    public static ChangeKind Stamp(EntityEntry<AuditableEntity> entry, long userId, DateTimeOffset now)
    {
        var entity = entry.Entity;

        switch (entry.State)
        {
            case EntityState.Added:
                entity.MarkCreated(userId, now);
                return ChangeKind.Create;

            case EntityState.Deleted:
                // The row stays: flag it instead, and let EF issue an UPDATE.
                entry.State = EntityState.Modified;
                entity.MarkDeleted(userId, now);
                return ChangeKind.Delete;

            case EntityState.Modified:
                // Who created a row, and when, never changes.
                entry.Property(nameof(AuditableEntity.CreatedBy)).IsModified = false;
                entry.Property(nameof(AuditableEntity.CreatedAt)).IsModified = false;

                var wasDeleted = (bool)entry.Property(nameof(AuditableEntity.IsDeleted)).OriginalValue!;

                if (!wasDeleted && entity.IsDeleted)
                {
                    if (entity.DeletedAt is null)
                    {
                        entity.MarkDeleted(userId, now);
                    }

                    return ChangeKind.Delete;
                }

                entity.MarkModified(userId, now);
                return wasDeleted && !entity.IsDeleted ? ChangeKind.Restore : ChangeKind.Update;

            default:
                return ChangeKind.None;
        }
    }
}
