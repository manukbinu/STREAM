using CompanyERP.Administration.Application.Organization;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Contracts.Organization;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CompanyERP.Administration.Infrastructure.Persistence;

/// <summary>
/// Notices, on every save, which companies, branches, financial years and financial periods are being inserted, changed, deleted or restored, and queues the event that tells
/// the destinations that subscribe to that kind of record (Identity, for companies and branches) about each one, to be saved in the same transaction. Nothing has to remember to do it: a new handler that changes a company is covered because the change itself is what is
/// observed, the way the change feed of permissions is in Identity. What each kind of change is, and what the event says, is decided by
/// <see cref="OrgEventFactory"/>; this only reads the change tracker.
/// </summary>
internal static class OrgChangeTracking
{
    /// <summary>The columns the platform stamps by itself. A row whose only changes are these has changed nothing anyone else keeps a copy of.</summary>
    private static readonly HashSet<string> Stamped =
    [
        nameof(AuditableEntity.CreatedBy),
        nameof(AuditableEntity.CreatedAt),
        nameof(AuditableEntity.ModifiedBy),
        nameof(AuditableEntity.ModifiedAt),
        nameof(AuditableEntity.DeletedBy),
        nameof(AuditableEntity.DeletedAt),
    ];

    public static void Stage(AdministrationDbContext context, long? workingCompanyId, TimeProvider timeProvider, ICurrentUser currentUser)
    {
        context.ChangeTracker.DetectChanges();

        var now = timeProvider.GetUtcNow();
        var changedBy = currentUser.UserId ?? SystemIdentity.SystemUserId;

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            switch (entry.Entity)
            {
                case Company company when KindOf(entry) is { } kind:
                    context.StageOrgEvent(OrgEventFactory.ForCompany(company, kind, changedBy, now));
                    break;

                case Branch branch when KindOf(entry) is { } kind:
                    context.StageOrgEvent(OrgEventFactory.ForBranch(branch, workingCompanyId ?? 0, kind, changedBy, now));
                    break;

                case FinancialYear year when KindOf(entry) is { } kind:
                    context.StageOrgEvent(OrgEventFactory.ForFinancialYear(year, workingCompanyId ?? 0, kind, changedBy, now));
                    break;

                case FinancialPeriod period when KindOf(entry) is { } kind:
                    context.StageOrgEvent(OrgEventFactory.ForFinancialPeriod(period, workingCompanyId ?? 0, kind, changedBy, now));
                    break;
            }
        }
    }

    private static OrgChangeKind? KindOf(EntityEntry entry)
    {
        var change = entry.State switch
        {
            EntityState.Added => RowChange.Added,
            EntityState.Deleted => RowChange.Removed,
            EntityState.Modified when HasChangedAColumn(entry) => RowChange.Modified,
            _ => RowChange.None,
        };

        var isDeleted = entry.Property(nameof(AuditableEntity.IsDeleted));
        var wasDeleted = entry.State == EntityState.Modified && (bool)isDeleted.OriginalValue!;
        return OrgEventFactory.KindOf(change, wasDeleted, (bool)isDeleted.CurrentValue!);
    }

    private static bool HasChangedAColumn(EntityEntry entry) =>
        entry.Properties.Any(property => property.IsModified && !property.Metadata.IsShadowProperty() && !Stamped.Contains(property.Metadata.Name));
}
