using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

internal static class OperationsErrors
{
    public static readonly Error BranchRequired = Error.Conflict("context.branch_required", "Select a branch first.");
}

internal static class OperationsReads
{
    /// <summary>PostgreSQL's row version, which every record carries.</summary>
    public const string VersionColumn = "xmin";

    public static uint VersionOf<T>(this IAdministrationDb db, T row)
        where T : AuditableEntity => db.Entry(row).Property<uint>(VersionColumn).CurrentValue;

    public static void ExpectVersion<T>(this IAdministrationDb db, T row, uint version)
        where T : AuditableEntity => db.Entry(row).Property<uint>(VersionColumn).OriginalValue = version;

    /// <summary>The names of these payment schedules, whichever branch added them: a record shows the one it has.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> PaymentScheduleNamesAsync(this IAdministrationDb db, IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.OfType<long>().Distinct().ToList();
        return await db.AcrossBranches<PaymentSchedule>(includeDeleted: true).AsNoTracking()
            .Where(schedule => wanted.Contains(schedule.Id))
            .ToDictionaryAsync(schedule => schedule.Id, schedule => schedule.Name, cancellationToken);
    }

    /// <summary>The names of these branches, deleted ones included, for the column that says where an entry was made.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> BranchNamesAsync(this IAdministrationDb db, IEnumerable<long> branchIds, CancellationToken cancellationToken)
    {
        var wanted = branchIds.Distinct().ToList();
        return await db.BranchesIncludingDeleted().AsNoTracking()
            .Where(branch => wanted.Contains(branch.Id))
            .ToDictionaryAsync(branch => branch.Id, branch => branch.Name, cancellationToken);
    }
}
