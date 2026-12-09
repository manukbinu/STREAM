using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CompanyERP.Common.Infrastructure.Persistence.Interceptors;

/// <summary>
/// The write side of company and branch isolation. Query filters only protect reads, so every write is checked here:
/// <list type="bullet">
/// <item>a new row is stamped with the active company, and with the active branch when there is one;</item>
/// <item>a new row that already names another company or branch is refused;</item>
/// <item>an existing row of another company can neither be changed nor deleted, and company and branch can never be edited.</item>
/// </list>
/// Company and branch are therefore never taken from a request body. System scope (background jobs with a stated reason) is
/// exempt; an unset context is an error.
/// </summary>
internal static class OrgWriteGuard
{
    public static void Enforce(EntityEntry<AuditableEntity> entry, IOrgContext org)
    {
        if (entry.Entity is not ICompanyScoped)
        {
            return;
        }

        switch (org.Kind)
        {
            case OrgScopeKind.System:
                return;

            case OrgScopeKind.Unset:
                throw new OrgContextNotSetException();
        }

        var companyId = org.CompanyId!.Value;
        var company = entry.Property(nameof(ICompanyScoped.CompanyId));
        var entityName = entry.Entity.GetType().Name;

        if (entry.State == EntityState.Added)
        {
            var named = (long)company.CurrentValue!;
            if (named == 0)
            {
                company.CurrentValue = companyId;
            }
            else if (named != companyId)
            {
                throw new OrgScopeViolationException($"A new {entityName} names company {named}, but the active company is {companyId}.");
            }

            if (entry.Entity is IBranchScoped && org.BranchId is { } activeBranch)
            {
                var branch = entry.Property(nameof(IBranchScoped.BranchId));
                var namedBranch = (long?)branch.CurrentValue;
                if (namedBranch is null)
                {
                    branch.CurrentValue = activeBranch;
                }
                else if (namedBranch != activeBranch)
                {
                    throw new OrgScopeViolationException($"A new {entityName} names branch {namedBranch}, but the active branch is {activeBranch}.");
                }
            }

            return;
        }

        // Modified or deleted: the row must already belong to the active company, and its ownership must not move.
        if ((long)company.OriginalValue! != companyId)
        {
            throw new OrgScopeViolationException($"{entityName} {entry.Entity.Id} belongs to another company.");
        }

        if (company.IsModified && !Equals(company.OriginalValue, company.CurrentValue))
        {
            throw new OrgScopeViolationException($"The company of {entityName} {entry.Entity.Id} cannot be changed.");
        }

        if (entry.Entity is IBranchScoped)
        {
            var branch = entry.Property(nameof(IBranchScoped.BranchId));
            if (branch.IsModified && !Equals(branch.OriginalValue, branch.CurrentValue))
            {
                throw new OrgScopeViolationException($"The branch of {entityName} {entry.Entity.Id} cannot be changed.");
            }

            if (org.BranchId is { } activeBranch && (long?)branch.OriginalValue is { } rowBranch && rowBranch != activeBranch)
            {
                throw new OrgScopeViolationException($"{entityName} {entry.Entity.Id} belongs to another branch.");
            }
        }
    }
}
