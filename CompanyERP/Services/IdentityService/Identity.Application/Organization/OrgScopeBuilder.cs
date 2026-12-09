using CompanyERP.Contracts.Security;

namespace CompanyERP.Identity.Application.Organization;

/// <summary>What the scope needs to know about a person.</summary>
/// <param name="HasAllCompaniesAccess">The person may use every company (the bootstrap administrator).</param>
public sealed record ScopeUser(bool HasAllCompaniesAccess, long? DefaultCompanyId, long? DefaultBranchId);

/// <summary>Identity's copy of a company, as the scope sees it.</summary>
public sealed record ScopeCompany(long Id, bool IsActive, bool IsSourceDeleted)
{
    /// <summary>Switched on and not deleted: the only kind of company that can be worked in.</summary>
    public bool IsUsable => IsActive && !IsSourceDeleted;
}

/// <summary>Identity's copy of a branch, as the scope sees it.</summary>
public sealed record ScopeBranch(long Id, long CompanyId, bool IsActive, bool IsSourceDeleted)
{
    public bool IsUsable => IsActive && !IsSourceDeleted;
}

/// <summary>One row of a person's access: a company (every branch of it when <paramref name="BranchId"/> is null) or one branch of it.</summary>
public sealed record ScopeAccess(long CompanyId, long? BranchId);

/// <summary>
/// Works out where a person may work, from what Identity knows: the person, its copies of Administration's companies and branches, and the person's access rows.
/// A pure function, so every rule is tested without a database, and the answer is the one every service enforces (it travels in the security snapshot).
///
/// <list type="bullet">
/// <item>A person with all-companies access has every company, each with every branch. Their access rows, if any, change nothing.</item>
/// <item>Anyone else has the companies they have a row for. A company is <c>AllBranches</c> when one of the rows has no branch; it then lists every branch of the
/// company (branches added later too, since the list is read when the snapshot is made). Otherwise it lists the branches assigned.</item>
/// <item>A company or branch that is switched off or deleted stays in the scope, flagged not usable: the assignment is not lost, and switching it back on restores
/// the access. Whether it may be worked in is the consumer's question (<c>IsUsable</c>).</item>
/// <item>The default company and branch are kept only while they are still in the scope; the branch only within the default company.</item>
/// <item>Everything is ordered by id, so the same data always gives the same answer.</item>
/// </list>
/// A row that names a company or branch the copies do not have (a copy that has not arrived yet) is left out rather than failing the person's every request.
/// </summary>
public static class OrgScopeBuilder
{
    public static OrgScope Build(
        ScopeUser user,
        IEnumerable<ScopeCompany> companies,
        IEnumerable<ScopeBranch> branches,
        IEnumerable<ScopeAccess> access)
    {
        var companyCopies = companies.GroupBy(company => company.Id).ToDictionary(group => group.Key, group => group.First());
        var branchCopies = branches
            .GroupBy(branch => branch.Id)
            .Select(group => group.First())
            .ToLookup(branch => branch.CompanyId);
        var rows = access.ToLookup(row => row.CompanyId);

        var companyIds = (user.HasAllCompaniesAccess ? companyCopies.Keys : rows.Select(group => group.Key).Where(companyCopies.ContainsKey))
            .Distinct()
            .Order()
            .ToList();

        var scope = new List<CompanyScope>(companyIds.Count);
        foreach (var companyId in companyIds)
        {
            var allBranches = user.HasAllCompaniesAccess || rows[companyId].Any(row => row.BranchId is null);
            var assigned = rows[companyId].Where(row => row.BranchId is not null).Select(row => row.BranchId!.Value).ToHashSet();

            var visible = branchCopies[companyId]
                .Where(branch => allBranches || assigned.Contains(branch.Id))
                .OrderBy(branch => branch.Id)
                .Select(branch => new BranchScope(branch.Id, branch.IsUsable))
                .ToList();

            scope.Add(new CompanyScope(companyId, companyCopies[companyId].IsUsable, allBranches, visible));
        }

        var defaultCompany = scope.FirstOrDefault(company => company.CompanyId == user.DefaultCompanyId);
        var defaultBranch = defaultCompany?.Branches.FirstOrDefault(branch => branch.BranchId == user.DefaultBranchId);

        return new OrgScope(user.HasAllCompaniesAccess, defaultCompany?.CompanyId, defaultBranch?.BranchId, scope);
    }
}
