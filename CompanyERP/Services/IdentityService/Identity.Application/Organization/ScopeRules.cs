using CompanyERP.Contracts.Security;

namespace CompanyERP.Identity.Application.Organization;

/// <summary>
/// Who may touch what, in terms of the caller's scope: the rules that stop an administrator from giving or managing more than they have themselves.
/// Pure, and used by every handler that manages another person, so the answer is the same everywhere.
/// </summary>
public static class ScopeRules
{
    /// <summary>Whether the caller may give or take away access to the whole company (every branch of it, present and future).</summary>
    public static bool CanManageWholeCompany(OrgScope caller, long companyId) =>
        caller.AllCompanies || caller.FindCompany(companyId) is { AllBranches: true };

    /// <summary>Whether the caller may give or take away access to this branch: they have it themselves, or every branch of its company.</summary>
    public static bool CanManageBranch(OrgScope caller, long companyId, long branchId) =>
        caller.AllCompanies
        || (caller.FindCompany(companyId) is { } company && (company.AllBranches || company.Branches.Any(branch => branch.BranchId == branchId)));

    /// <summary>Whether the caller may give or take away this one piece of access (a company as a whole when <paramref name="branchId"/> is null).</summary>
    public static bool CanManage(OrgScope caller, long companyId, long? branchId) =>
        branchId is null ? CanManageWholeCompany(caller, companyId) : CanManageBranch(caller, companyId, branchId.Value);

    /// <summary>
    /// Whether everything a person may use lies inside the caller's own scope: the condition for the caller to edit, switch off, delete, restore, reset or change
    /// the access of that person. Someone with all-companies access is covered only by a caller who has it too. Someone with no access at all is covered by anyone.
    /// </summary>
    public static bool Covers(OrgScope caller, bool targetHasAllCompanies, IEnumerable<ScopeAccess> targetAccess)
    {
        if (caller.AllCompanies)
        {
            return true;
        }

        return !targetHasAllCompanies && targetAccess.All(row => CanManage(caller, row.CompanyId, row.BranchId));
    }
}
