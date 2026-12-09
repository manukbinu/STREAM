using CompanyERP.Contracts.Security;
using CompanyERP.SharedKernel.Organization;

namespace CompanyERP.Administration.Application.WorkingContexts;

/// <summary>What a person last chose in one company, as it was remembered.</summary>
/// <param name="CompanyId">The company it was chosen in.</param>
/// <param name="BranchId">The branch they used there, or null when none was chosen.</param>
/// <param name="FinancialPeriodId">The period they used there, or null.</param>
/// <param name="UsedAt">When they chose it. The latest of a person's rows is where the next sign-in starts.</param>
/// <param name="Id">The row's id, which settles a tie between two rows used at the same moment: the later row wins.</param>
public sealed record RememberedContext(long CompanyId, long? BranchId, long? FinancialPeriodId, DateTimeOffset UsedAt, long Id = 0);

/// <summary>
/// A financial period a person may choose to work in: live, switched on and not a draft, in a year that is switched on and not a draft too. A Closed or Locked one is
/// among them, to be read; it accepts nothing new.
/// </summary>
public sealed record SelectablePeriod(
    long Id,
    long YearId,
    string YearCode,
    string YearName,
    string Code,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    FinancialPeriodStatus Status);

/// <summary>The company, branch and financial period a person works in, as far as they could be settled.</summary>
/// <param name="CompanyId">The company, or null when there is none to settle on.</param>
/// <param name="BranchId">The branch, or null.</param>
/// <param name="FinancialPeriodId">The financial period, or null.</param>
/// <param name="PeriodsAvailable">Whether the company has a period that could have been chosen. When it has none, no period is missing: there is nothing to choose.</param>
public sealed record ResolvedContext(long? CompanyId, long? BranchId, long? FinancialPeriodId = null, bool PeriodsAvailable = false)
{
    /// <summary>
    /// What is still to be chosen: the company first. With no company there is nothing to say about a branch or a period, so they are not named until there is one.
    /// </summary>
    public IReadOnlyList<string> Missing
    {
        get
        {
            if (CompanyId is null)
            {
                return [MissingContext.Company];
            }

            var missing = new List<string>(2);
            if (BranchId is null)
            {
                missing.Add(MissingContext.Branch);
            }

            if (PeriodsAvailable && FinancialPeriodId is null)
            {
                missing.Add(MissingContext.FinancialPeriod);
            }

            return missing;
        }
    }
}

/// <summary>
/// Decides what a person works in when they have not said: the same rule at every sign-in, on every device, written once and tested on its own. It reads
/// only what it is given (the person's scope from their security snapshot, and what they last chose), so it can be tried with any combination. The first
/// rule that gives an answer wins.
/// <list type="bullet">
/// <item>Company: the one they used last, if it is still usable; else the one they were given as their default, if it is usable; else the only company they can use; else none.</item>
/// <item>Branch, within that company: the one they used last there, if they may still use it; else their default branch, if it is a branch of that company they may use; else the only branch of it they may use; else none.</item>
/// <item>Financial period, within that company (<see cref="ResolvePeriod"/>): the one they used last there, if it can still be chosen; else the Open period that contains today (the company's today); else the latest Open period; else the latest period that can be chosen; else none, and nothing is missing.</item>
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

    /// <summary>
    /// The financial period a person works in within a company, the first rule that gives one: the one they used last there, if it can still be chosen; else the Open
    /// period that contains <paramref name="today"/>; else the latest Open period; else the latest period that can be chosen. A company with none to choose gives none,
    /// and that is not something missing. "Latest" is the one that starts last.
    /// </summary>
    /// <param name="selectable">The company's periods a person may choose (see <see cref="SelectablePeriod"/>).</param>
    /// <param name="rememberedPeriodId">The period they used last in this company, if they ever chose one.</param>
    /// <param name="today">The company's date today, in the company's time zone (UTC until it has one).</param>
    public static long? ResolvePeriod(IReadOnlyList<SelectablePeriod> selectable, long? rememberedPeriodId, DateOnly today)
    {
        if (rememberedPeriodId is { } used && selectable.Any(period => period.Id == used))
        {
            return used;
        }

        var open = selectable.Where(period => period.Status == FinancialPeriodStatus.Open).ToList();

        // Periods of a company do not overlap, so at most one holds today; the order only makes the answer the same whatever order they arrive in.
        var current = open
            .Where(period => period.StartDate <= today && today <= period.EndDate)
            .OrderByDescending(period => period.StartDate)
            .ThenByDescending(period => period.Id)
            .FirstOrDefault();
        if (current is not null)
        {
            return current.Id;
        }

        return (open.Count > 0 ? open : selectable)
            .OrderByDescending(period => period.StartDate)
            .ThenByDescending(period => period.Id)
            .Select(period => (long?)period.Id)
            .FirstOrDefault();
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
