using System.Reflection;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CompanyERP.Common.Infrastructure.Persistence.Interceptors;

/// <summary>One write to a period-scoped row that the period must approve.</summary>
internal readonly record struct PeriodWrite(ChangeKind Kind, long PeriodId, long CompanyId, DateOnly? Date, string EntityName);

/// <summary>
/// The backstop of the posting checks: whatever handler wrote a period-scoped row, a save is refused unless the row's financial period is
/// open (not a draft, not inactive, not closed, not locked) and the row's transaction date lies inside it. Frozen means frozen: every
/// change to a row of a closed period is refused, except to properties marked <see cref="SettlementDataAttribute"/>.
/// <para>
/// The command pipeline asks the same questions earlier, to give a friendly answer; this is what makes them impossible to skip. The
/// questions themselves are <see cref="PeriodRules"/>, so both give the same code and the same words.
/// </para>
/// </summary>
internal static class PeriodWriteGuard
{
    /// <summary>The writes of this save that the period has a say in.</summary>
    public static List<PeriodWrite> Collect(IEnumerable<TrackedChange> changes)
    {
        var writes = new List<PeriodWrite>();

        foreach (var change in changes)
        {
            if (change.Entry.Entity is not IFinancialPeriodScoped scoped)
            {
                continue;
            }

            if (change.Kind == ChangeKind.Update && ChangesOnlySettlementData(change.Entry))
            {
                continue;
            }

            var periodId = change.Kind == ChangeKind.Create
                ? scoped.FinancialPeriodId
                : (long)change.Entry.Property(nameof(IFinancialPeriodScoped.FinancialPeriodId)).OriginalValue!;

            // Deleting a record posts nothing, so its date is not in question; the period still has to be open for it.
            DateOnly? date = change.Kind == ChangeKind.Delete ? null : TransactionDateOf(change.Entry.Entity);
            if (date is null && change.Kind == ChangeKind.Create)
            {
                throw new InvalidOperationException($"A new {change.Entry.Entity.GetType().Name} belongs to a financial period but has no transaction date (or no parent record that has one).");
            }

            writes.Add(new PeriodWrite(change.Kind, periodId, scoped.CompanyId, date, change.Entry.Entity.GetType().Name));
        }

        return writes;
    }

    /// <summary>Throws <see cref="PeriodViolationException"/> for the first write the period refuses. <paramref name="periods"/> holds what was read (with a lock) for every period named.</summary>
    public static void Evaluate(List<PeriodWrite> writes, IReadOnlyDictionary<long, FinancialPeriodInfo?> periods)
    {
        foreach (var write in writes)
        {
            periods.TryGetValue(write.PeriodId, out var period);

            var failure = PeriodRules.CheckStatus(period, write.CompanyId);
            if (failure is null && write.Date is { } date)
            {
                failure = PeriodRules.CheckDate(period!, date);
            }

            if (failure is not null)
            {
                throw new PeriodViolationException(failure);
            }
        }
    }

    private static DateOnly? TransactionDateOf(AuditableEntity entity) => entity switch
    {
        ITransactionDated dated => dated.TransactionDate,
        IPostingChild child => child.PostingParent?.TransactionDate,
        _ => null,
    };

    /// <summary>
    /// True when nothing but settlement data (or nothing at all, beyond the audit stamps) changed. Such a save is not a change to the posted
    /// record, so a closed period does not stop it.
    /// </summary>
    private static bool ChangesOnlySettlementData(EntityEntry<AuditableEntity> entry)
    {
        var changed = entry.Properties
            .Where(property => property.IsModified && !property.Metadata.IsShadowProperty() && !AuditColumns.Names.Contains(property.Metadata.Name))
            .Select(property => property.Metadata)
            .ToList();

        return changed.All(property => property.PropertyInfo?.GetCustomAttribute<SettlementDataAttribute>(inherit: true) is not null);
    }
}
