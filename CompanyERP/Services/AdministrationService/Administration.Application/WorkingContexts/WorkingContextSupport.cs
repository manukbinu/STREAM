using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Application.Common;
using CompanyERP.Administration.Domain.WorkingContexts;
using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.WorkingContexts;

/// <summary>What the three working-context handlers share: who may choose what, and how a choice is looked up.</summary>
internal static class WorkingContextSupport
{
    public static readonly Error CompanyNotAuthorized = Error.Forbidden(ContextCodes.CompanyNotAuthorized, "You cannot work in that company.");

    public static readonly Error BranchNotAuthorized = Error.Forbidden(ContextCodes.BranchNotAuthorized, "You cannot work in that branch.");

    public static RememberedContext ToRemembered(UserWorkingContext row) =>
        new(row.WorkingCompanyId, row.LastBranchId, row.LastFinancialPeriodId, row.UsedAt, row.Id);

    public static async Task<IReadOnlyList<RememberedContext>> LoadRememberedAsync(IAdministrationDb db, long userId, CancellationToken cancellationToken) =>
        await db.UserWorkingContexts.AsNoTracking()
            .Where(row => row.UserId == userId)
            .Select(row => new RememberedContext(row.WorkingCompanyId, row.LastBranchId, row.LastFinancialPeriodId, row.UsedAt, row.Id))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// The companies the person may choose: the usable ones of their scope whose own row, in this service, is switched on and not deleted. Identity's copy
    /// of a company can be a moment behind, so the company's row has the last word on whether it exists; the scope decides whether the person may have it.
    /// </summary>
    public static async Task<IReadOnlyList<ContextRef>> LoadChoosableCompaniesAsync(IAdministrationDb db, OrgScope scope, CancellationToken cancellationToken)
    {
        var usable = scope.UsableCompanies.Select(company => company.CompanyId).ToArray();
        if (usable.Length == 0)
        {
            return [];
        }

        return await db.Companies.AsNoTracking()
            .Where(company => usable.Contains(company.Id) && company.IsActive)
            .OrderBy(company => SqlText.Lower(company.Name))
            .ThenBy(company => company.Id)
            .Select(company => new ContextRef(company.Id, company.Code, company.Name))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The scope as far as this service can confirm it: companies that have no live, switched-on row here are left out, so the rules of
    /// <see cref="WorkingContextResolver"/> never settle on one that does not exist.
    /// </summary>
    public static OrgScope Confirmed(OrgScope scope, IReadOnlyList<ContextRef> choosable)
    {
        var ids = choosable.Select(company => company.Id).ToHashSet();
        return scope with { Companies = [.. scope.Companies.Where(company => ids.Contains(company.CompanyId))] };
    }

    /// <summary>
    /// Makes one company the one this request reads and writes, so the platform's own company filter does the isolating when its branches are read.
    /// The caller has already established that the person may use it. The branches are the ones they may use there, exactly as the context middleware sets them.
    /// </summary>
    public static void WorkIn(OrgContext org, CompanyScope company) =>
        org.SetScoped(
            company.CompanyId,
            branchId: null,
            financialPeriodId: null,
            BranchAccess.Only(company.Branches.Where(branch => branch.IsUsable).Select(branch => branch.BranchId)));

    /// <summary>The branch as the header shows it, if it is a switched-on, undeleted branch of the company this request is working in.</summary>
    public static Task<ContextRef?> FindBranchAsync(IAdministrationDb db, long companyId, long branchId, CancellationToken cancellationToken) =>
        db.Branches.AsNoTracking()
            .Where(branch => branch.CompanyId == companyId && branch.Id == branchId && branch.IsActive)
            .Select(branch => new ContextRef(branch.Id, branch.Code, branch.Name))
            .FirstOrDefaultAsync(cancellationToken);
}
