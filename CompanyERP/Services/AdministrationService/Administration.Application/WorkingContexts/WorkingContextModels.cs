namespace CompanyERP.Administration.Application.WorkingContexts;

/// <summary>A company, branch or other thing a person can choose, as the header shows it.</summary>
public sealed record ContextRef(long Id, string Code, string Name);

/// <summary>A financial year, as the header shows it.</summary>
public sealed record FinancialYearRef(long Id, string Code, string Name);

/// <summary>
/// A financial period, as the header shows it: the year it belongs to, its calendar dates (<c>yyyy-MM-dd</c>) and its status in lower case (<c>open</c>, <c>closed</c>,
/// <c>locked</c>; a draft is never offered). A Closed or Locked period can be chosen, to read what was posted in it; it accepts nothing new.
/// </summary>
public sealed record FinancialPeriodRef(long Id, string Code, string Name, long YearId, DateOnly StartDate, DateOnly EndDate, string Status);

/// <summary>What the person is working in. A value that could not be settled is null, and is named in <see cref="WorkingContext.Missing"/>.</summary>
public sealed record CurrentContext(ContextRef? Company, ContextRef? Branch, FinancialYearRef? FinancialYear, FinancialPeriodRef? FinancialPeriod);

/// <summary>The working context of the signed-in person: what they work in, what is still to choose, and the companies they may choose from.</summary>
/// <param name="Current">The company, branch, year and period they work in.</param>
/// <param name="Missing">
/// What could not be settled and has to be chosen: <see cref="MissingContext.Company"/>, then, once there is a company, <see cref="MissingContext.Branch"/> and
/// <see cref="MissingContext.FinancialPeriod"/>. A company with no period that can be chosen has nothing missing: there is nothing to choose.
/// </param>
/// <param name="Companies">The companies they may choose: the ones in their scope that are switched on and not deleted.</param>
public sealed record WorkingContext(CurrentContext Current, IReadOnlyList<string> Missing, IReadOnlyList<ContextRef> Companies);

/// <summary>What can be chosen within one company: the branches the person may use, and its years and periods that are switched on and not drafts.</summary>
public sealed record ContextOptions(ContextRef Company, IReadOnlyList<ContextRef> Branches, IReadOnlyList<FinancialYearRef> Years, IReadOnlyList<FinancialPeriodRef> Periods);

/// <summary>The words <see cref="WorkingContext.Missing"/> is made of. The Angular app switches on them.</summary>
public static class MissingContext
{
    public const string Company = "company";
    public const string Branch = "branch";
    public const string FinancialPeriod = "financialPeriod";
}
