using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Common.Infrastructure.Persistence.Interceptors;

/// <summary>The standard columns the platform maintains itself. They are never part of what a record "changed", for the activity log or for the period guard.</summary>
internal static class AuditColumns
{
    public static IReadOnlySet<string> Names { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(Entity.Id),
        nameof(AuditableEntity.CreatedBy),
        nameof(AuditableEntity.CreatedAt),
        nameof(AuditableEntity.ModifiedBy),
        nameof(AuditableEntity.ModifiedAt),
        nameof(AuditableEntity.DeletedBy),
        nameof(AuditableEntity.DeletedAt),
        nameof(AuditableEntity.IsDeleted),
    };
}
