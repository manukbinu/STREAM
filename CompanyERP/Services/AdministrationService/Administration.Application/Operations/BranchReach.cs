using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// How far across the company's branches each Operations list reaches, as the company has chosen it (Operations, Branch-wise Settings;
/// docs/adr/0041). While a list is shared a person sees every branch's entries, and may change them as far as their permissions go; while it
/// is branch-wise they see those of the branch they are working in, or with none selected those of the branches they may use.
/// <para>
/// A handler reads through <see cref="VisibleAsync{T}"/> and calls <see cref="PrepareWriteAsync{T}"/> before it changes a row. One that
/// forgets gets the platform's own branch filter and write guard, so it sees and changes less, never more.
/// </para>
/// </summary>
internal sealed class BranchReach(IAdministrationDb db, OrgContext org)
{
    // What the person chose, remembered before anything widens the context.
    private (long? Branch, BranchAccess? Access)? chosen;
    private OperationsSettings? settings;
    private bool settingsRead;

    private (long? Branch, BranchAccess? Access) Chosen => chosen ??= (org.BranchId, org.BranchAccess);

    /// <summary>The branch a new entry is made in, or null if none is selected.</summary>
    public long? SelectedBranch => Chosen.Branch;

    public async Task<bool> IsBranchWiseAsync<T>(CancellationToken cancellationToken)
        where T : BranchEntity
    {
        if (!settingsRead)
        {
            settings = await db.OperationsSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            settingsRead = true;
        }

        return settings is not null && ChoiceFor(typeof(T), settings);
    }

    private static bool ChoiceFor(Type list, OperationsSettings settings) =>
        list == typeof(Customer) ? settings.CustomersBranchWise
        : list == typeof(Supplier) ? settings.SuppliersBranchWise
        : list == typeof(PaymentSchedule) ? settings.PaymentSchedulesBranchWise
        : list == typeof(TermsAndConditions) ? settings.TermsBranchWise
        : list == typeof(DocumentType) ? settings.DocumentTypesBranchWise
        : throw new InvalidOperationException($"{list.Name} is not one of the lists a company can keep branch-wise.");

    /// <summary>The entries of a list the person may see.</summary>
    public async Task<IQueryable<T>> VisibleAsync<T>(bool includeDeleted, CancellationToken cancellationToken)
        where T : BranchEntity
    {
        var (branch, access) = Chosen;
        var rows = db.AcrossBranches<T>(includeDeleted);

        if (!await IsBranchWiseAsync<T>(cancellationToken))
        {
            return rows;
        }

        if (branch is { } selected)
        {
            return rows.Where(row => row.BranchId == selected);
        }

        var allowed = access ?? BranchAccess.None;
        if (allowed.IsAll)
        {
            return rows;
        }

        var ids = allowed.ToArray();
        return rows.Where(row => ids.Contains(row.BranchId));
    }

    /// <summary>The live entries a name must differ from: every branch's while the list is shared, the one branch's while it is branch-wise.</summary>
    public async Task<IQueryable<T>> NamesakesAsync<T>(long branchId, CancellationToken cancellationToken)
        where T : BranchEntity
    {
        var rows = db.AcrossBranches<T>();
        return await IsBranchWiseAsync<T>(cancellationToken) ? rows.Where(row => row.BranchId == branchId) : rows;
    }

    /// <summary>Lets the person change another branch's entry of a shared list: the platform's write guard otherwise allows only the selected branch.</summary>
    public async Task PrepareWriteAsync<T>(CancellationToken cancellationToken)
        where T : BranchEntity
    {
        _ = Chosen;
        if (!await IsBranchWiseAsync<T>(cancellationToken))
        {
            org.SetScoped(org.CompanyId!.Value, branchId: null, org.FinancialPeriodId, BranchAccess.All);
        }
    }
}
