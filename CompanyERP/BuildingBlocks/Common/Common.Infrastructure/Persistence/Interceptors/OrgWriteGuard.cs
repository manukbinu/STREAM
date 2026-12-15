using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CompanyERP.Common.Infrastructure.Persistence.Interceptors;

/// <summary>
/// The write side of company, branch and financial period isolation. Query filters only protect reads, so every write is checked here:
/// <list type="bullet">
/// <item>a new row is stamped with the active company, and, where it has them, with the selected branch and the selected financial period,
/// which must therefore have been selected;</item>
/// <item>a new row that already names another company, branch or period is refused, except a company-wide row (no branch, no period) that names a company
/// which is itself being made in the same save: what a company is made with, its first financial year, is part of making it, and belongs to nobody else;</item>
/// <item>an existing row of another company, or of a branch the user may not use, can neither be changed nor deleted, and company, branch and
/// period can never be edited: a row never moves.</item>
/// </list>
/// Company, branch and period are therefore never taken from a request body. System scope (background jobs with a stated reason) is exempt,
/// but must name them itself; an unset context is an error. Whether the period accepts the write at all is <see cref="PeriodWriteGuard"/>'s question.
/// </summary>
internal static class OrgWriteGuard
{
    /// <param name="companiesMade">The ids of the companies that are being made in the save this row is part of, worked out once by the caller.</param>
    public static void Enforce(EntityEntry<AuditableEntity> entry, IOrgContext org, IReadOnlySet<long> companiesMade)
    {
        if (entry.Entity is not ICompanyScoped)
        {
            return;
        }

        if (NamesACompanyMadeInThisSave(entry, companiesMade))
        {
            return;
        }

        var entityName = entry.Entity.GetType().Name;

        switch (org.Kind)
        {
            case OrgScopeKind.System:
                if (entry.State == EntityState.Added)
                {
                    RequireNamed(entry, entityName);
                }

                return;

            case OrgScopeKind.Unset:
                throw new OrgContextNotSetException();
        }

        var companyId = org.CompanyId!.Value;

        if (entry.State == EntityState.Added)
        {
            Stamp(entry, org, companyId, entityName);
            return;
        }

        CheckExisting(entry, org, companyId, entityName);
    }

    /// <summary>
    /// Whether a new company-wide row names a company that is being made in this very save. The company is nobody's working company yet, so the row cannot be
    /// stamped with one; it names the company itself (never from a request: only the code that makes the company can know the id it is given), and the company
    /// being new in the same save is what lets it. A row of a branch or a financial period is never let through this way: those need the branch and the period to be selected.
    /// </summary>
    private static bool NamesACompanyMadeInThisSave(EntityEntry<AuditableEntity> entry, IReadOnlySet<long> companiesMade)
    {
        if (entry.State != EntityState.Added || entry.Entity is IBranchScoped or IFinancialPeriodScoped)
        {
            return false;
        }

        var named = (long)entry.Property(nameof(ICompanyScoped.CompanyId)).CurrentValue!;
        return named != 0 && companiesMade.Contains(named);
    }

    /// <summary>A background job has no working context to stamp from, so what it creates must say where it belongs.</summary>
    private static void RequireNamed(EntityEntry<AuditableEntity> entry, string entityName)
    {
        RequireNamedValue(entry, nameof(ICompanyScoped.CompanyId), "company", entityName);

        if (entry.Entity is IBranchScoped)
        {
            RequireNamedValue(entry, nameof(IBranchScoped.BranchId), "branch", entityName);
        }

        if (entry.Entity is IFinancialPeriodScoped)
        {
            RequireNamedValue(entry, nameof(IFinancialPeriodScoped.FinancialPeriodId), "financial period", entityName);
        }
    }

    private static void RequireNamedValue(EntityEntry<AuditableEntity> entry, string property, string what, string entityName)
    {
        if ((long)entry.Property(property).CurrentValue! == 0)
        {
            throw new OrgScopeViolationException($"A background job must name the {what} of a new {entityName}.");
        }
    }

    private static void Stamp(EntityEntry<AuditableEntity> entry, IOrgContext org, long companyId, string entityName)
    {
        StampValue(entry, nameof(ICompanyScoped.CompanyId), companyId, "company", entityName);

        if (entry.Entity is IBranchScoped)
        {
            var branchId = org.BranchId ?? throw new OrgContextNotSetException($"Select a branch before creating a {entityName}.");
            StampValue(entry, nameof(IBranchScoped.BranchId), branchId, "branch", entityName);
        }

        if (entry.Entity is IFinancialPeriodScoped)
        {
            var periodId = org.FinancialPeriodId ?? throw new OrgContextNotSetException($"Select a financial period before creating a {entityName}.");
            StampValue(entry, nameof(IFinancialPeriodScoped.FinancialPeriodId), periodId, "financial period", entityName);
        }
    }

    private static void StampValue(EntityEntry<AuditableEntity> entry, string property, long active, string what, string entityName)
    {
        var member = entry.Property(property);
        var named = (long)member.CurrentValue!;

        if (named == 0)
        {
            member.CurrentValue = active;
        }
        else if (named != active)
        {
            throw new OrgScopeViolationException($"A new {entityName} names {what} {named}, but the active {what} is {active}.");
        }
    }

    private static void CheckExisting(EntityEntry<AuditableEntity> entry, IOrgContext org, long companyId, string entityName)
    {
        // Modified or deleted: the row must already belong to the active company, and its ownership must not move.
        var company = entry.Property(nameof(ICompanyScoped.CompanyId));
        if ((long)company.OriginalValue! != companyId)
        {
            throw new OrgScopeViolationException($"{entityName} {entry.Entity.Id} belongs to another company.");
        }

        RequireUnchanged(entry, nameof(ICompanyScoped.CompanyId), "company", entityName);

        if (entry.Entity is IBranchScoped)
        {
            RequireUnchanged(entry, nameof(IBranchScoped.BranchId), "branch", entityName);

            var rowBranch = (long)entry.Property(nameof(IBranchScoped.BranchId)).OriginalValue!;
            if (org.BranchId is { } selected)
            {
                if (rowBranch != selected)
                {
                    throw new OrgScopeViolationException($"{entityName} {entry.Entity.Id} belongs to another branch.");
                }
            }
            else
            {
                var access = org.BranchAccess
                    ?? throw new OrgContextNotSetException("No branch is selected and the branches you may use are not set, so branch data cannot be changed.");
                if (!access.Allows(rowBranch))
                {
                    throw new OrgScopeViolationException($"{entityName} {entry.Entity.Id} belongs to a branch you may not use.");
                }
            }
        }

        // The period is the row's own, whatever period is selected now: a correction to an old record does not need the header to be moved.
        // Whether that period is still open is the period guard's question.
        if (entry.Entity is IFinancialPeriodScoped)
        {
            RequireUnchanged(entry, nameof(IFinancialPeriodScoped.FinancialPeriodId), "financial period", entityName);
        }
    }

    private static void RequireUnchanged(EntityEntry<AuditableEntity> entry, string property, string what, string entityName)
    {
        var member = entry.Property(property);
        if (member.IsModified && !Equals(member.OriginalValue, member.CurrentValue))
        {
            throw new OrgScopeViolationException($"The {what} of {entityName} {entry.Entity.Id} cannot be changed.");
        }
    }
}
