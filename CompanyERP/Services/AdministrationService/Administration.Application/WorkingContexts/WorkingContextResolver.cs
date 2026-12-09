using CompanyERP.Contracts.Security;

namespace CompanyERP.Administration.Application.WorkingContexts;

/// <summary>What a person last chose in one company, as it was remembered.</summary>
/// <param name="CompanyId">The company it was chosen in.</param>
/// <param name="BranchId">The branch they used there, or null when none was chosen.</param>
/// <param name="FinancialPeriodId">The period they used there (Stage 5B), or null.</param>
/// <param name="UsedAt">When they chose it. The latest of a person's rows is where the next sign-in starts.</param>
/// <param name="Id">The row's id, which settles a tie between two rows used at the same moment: the later row wins.</param>
public sealed record RememberedContext(long CompanyId, long? BranchId, long? FinancialPeriodId, DateTimeOffset UsedAt, long Id = 0);

/// <summary>The company and branch a person works in, as far as they could be settled.</summary>
public sealed record ResolvedContext(long? CompanyId, long? BranchId)
{
    /// <summary>
    /// What is still to be chosen: the company first. With no company there is nothing to say about a branch, so it is not named until there is one.
    /// </summary>
    public IReadOnlyList<string> Missing => CompanyId is null
        ? [MissingContext.Company]
        : BranchId is null ? [MissingContext.Branch] : [];
}

/// <summary>
/// Decides what a person works in when they have not said: the same rule at every sign-in, on every device, written once and tested on its own. It reads
/// only what it is given (the person's scope from their security snapshot, and what they last chose), so it can be tried with any combination. The first
/// rule that gives an answer wins.
/// <list type="bullet">
/// <item>Company: the one they used last, if it is still usable; else the one they were given as their default, if it is usable; else the only company they can use; else none.</item>
/// <item>Branch, within that company: the one they used last there, if they may still use it; else their default branch, if it is a branch of that company they may use; else the only branch of it they may use; else none.</item>
/// </list>
/// "Usable" is the scope's own word: switched on, not deleted, and in the person's scope. A choice that is no longer usable is skipped, not reported.
/// </summary>
public static class WorkingContextResolver
{
    public static ResolvedContext Resolve(OrgScope scope, IReadOnlyList<RememberedContext> remembered)
    {
        var companyId = ResolveCompany(scope, remembered);
        return new ResolvedContext(companyId, companyId is { } company ? ResolveBranch(scope, company, remembered) : null);
    }

    public static long? ResolveCompany(OrgScope scope, IReadOnlyList<RememberedContext> remembered)
    {
        // The one they used last. Only the latest row counts: an older one is a company they have since left.
        var latest = remembered
            .OrderByDescending(row => row.UsedAt)
            .ThenByDescending(row => row.Id)
            .FirstOrDefault();

        if (latest is not null && scope.CanUseCompany(latest.CompanyId))
        {
            return latest.CompanyId;
        }

        if (scope.DefaultCompanyId is { } defaultCompany && scope.CanUseCompany(defaultCompany))
        {
            return defaultCompany;
        }

        var usable = scope.UsableCompanies.Select(company => company.CompanyId).Distinct().ToList();
        return usable.Count == 1 ? usable[0] : null;
    }

    public static long? ResolveBranch(OrgScope scope, long companyId, IReadOnlyList<RememberedContext> remembered)
    {
        // What they used in this company (a company has one row per person; if there were two, the later wins).
        var row = remembered
            .Where(candidate => candidate.CompanyId == companyId)
            .OrderByDescending(candidate => candidate.UsedAt)
            .ThenByDescending(candidate => candidate.Id)
            .FirstOrDefault();

        if (row?.BranchId is { } used && scope.CanUseBranch(companyId, used))
        {
            return used;
        }

        // The default branch is only a branch of the default company: it counts for another company only if it happens to be one of that company's.
        if (scope.DefaultBranchId is { } defaultBranch && scope.CanUseBranch(companyId, defaultBranch))
        {
            return defaultBranch;
        }

        var company = scope.FindCompany(companyId);
        var usable = company is { IsUsable: true }
            ? company.Branches.Where(branch => branch.IsUsable).Select(branch => branch.BranchId).Distinct().ToList()
            : [];

        return usable.Count == 1 ? usable[0] : null;
    }
}
