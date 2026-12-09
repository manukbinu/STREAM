using System.Text.Json.Serialization;

namespace CompanyERP.Contracts.Security;

/// <summary>One branch of a company that a person is assigned to, and whether it may be worked in right now.</summary>
/// <param name="IsUsable">The branch is active and not deleted. A branch that is not usable stays in the scope (so it can still be found and restored) but cannot be selected or read as data.</param>
public sealed record BranchScope(long BranchId, bool IsUsable);

/// <summary>One company in a person's scope.</summary>
/// <param name="IsUsable">The company is active and not deleted. Only a usable company can be selected as the working company.</param>
/// <param name="AllBranches">The person is assigned to every branch of the company, including branches added later.</param>
/// <param name="Branches">
/// The branches of the company that belong to the scope: every branch the company has when <paramref name="AllBranches"/>, otherwise the ones assigned,
/// each with whether it is usable.
/// </param>
public sealed record CompanyScope(long CompanyId, bool IsUsable, bool AllBranches, IReadOnlyList<BranchScope> Branches)
{
    /// <summary>Whether the branch is in this company's scope and may be worked in.</summary>
    public bool CanUseBranch(long branchId)
    {
        foreach (var branch in Branches)
        {
            if (branch.BranchId == branchId)
            {
                return IsUsable && branch.IsUsable;
            }
        }

        return false;
    }
}

/// <summary>
/// Which companies and branches a person may work in: the organizational half of an access decision. What they may <em>do</em> is the permission
/// list; this is <em>where</em>. Both have to pass. Identity computes it from the person's assignments and its replica of Administration's companies
/// and branches, so a company that is switched off or deleted drops out of the scope without any assignment being lost.
/// </summary>
/// <param name="AllCompanies">The person may use every company, present and future (the bootstrap administrator). <paramref name="Companies"/> then lists every company anyway, so a reader never needs a special case to validate an id.</param>
/// <param name="DefaultCompanyId">The company the person starts in on a first sign-in, if one was set and is still in their scope.</param>
/// <param name="DefaultBranchId">The branch they start in, within the default company.</param>
/// <param name="Companies">Every company the person is assigned to (or every company, for <paramref name="AllCompanies"/>), whatever its state.</param>
public sealed record OrgScope(bool AllCompanies, long? DefaultCompanyId, long? DefaultBranchId, IReadOnlyList<CompanyScope> Companies)
{
    /// <summary>No company at all: a person who has not been assigned to one.</summary>
    public static OrgScope None { get; } = new(false, null, null, []);

    public CompanyScope? FindCompany(long companyId)
    {
        foreach (var company in Companies)
        {
            if (company.CompanyId == companyId)
            {
                return company;
            }
        }

        return null;
    }

    /// <summary>Whether the company is in the scope at all (any state): what a list of companies is limited to.</summary>
    public bool Contains(long companyId) => FindCompany(companyId) is not null;

    /// <summary>Whether the company is in the scope and may be worked in.</summary>
    public bool CanUseCompany(long companyId) => FindCompany(companyId) is { IsUsable: true };

    /// <summary>Whether the branch is in the scope of that company and may be worked in.</summary>
    public bool CanUseBranch(long companyId, long branchId) => FindCompany(companyId)?.CanUseBranch(branchId) ?? false;

    /// <summary>The companies that may be chosen as the working company. Worked out from <see cref="Companies"/>, so it is never written into a snapshot.</summary>
    [JsonIgnore]
    public IEnumerable<CompanyScope> UsableCompanies => Companies.Where(company => company.IsUsable);
}
