using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.WorkingContexts;

/// <summary>
/// What a person last chose to work in, for one company: the branch and the financial period, and when. One live row per person and
/// company. The next sign-in, on any device, starts where the person left off, and switching back to a company restores the branch used there.
/// <para>
/// It is not company data, so it is not a company-scoped entity: it belongs to a person and names several companies, and it has to be read across
/// them to find the one used last. The company is therefore called <see cref="WorkingCompanyId"/>, not <c>CompanyId</c>, which the table standard
/// reserves for rows a company owns. The platform does not audit it: remembering a choice is not news, and the choice itself is one
/// <c>ChangeActiveCompany</c>, <c>ChangeActiveBranch</c> or <c>ChangeActiveFinancialPeriod</c> entry written by the handler.
/// </para>
/// </summary>
[NotAudited]
public sealed class UserWorkingContext : AuditableEntity
{
    private UserWorkingContext()
    {
    }

    /// <summary>The person: the id of a user of the Identity service. A logical reference only: no key crosses a service boundary.</summary>
    public long UserId { get; private set; }

    /// <summary>The company this choice is about.</summary>
    public long WorkingCompanyId { get; private set; }

    /// <summary>The branch last used in that company, or null when none was chosen. A branch of <see cref="WorkingCompanyId"/>: the database refuses any other.</summary>
    public long? LastBranchId { get; private set; }

    /// <summary>The financial period last used in that company, or null when none was chosen (or the company has none to choose). A period of <see cref="WorkingCompanyId"/>: the database refuses any other.</summary>
    public long? LastFinancialPeriodId { get; private set; }

    /// <summary>When the person last chose this company. The most recent row of a person is where the next sign-in starts.</summary>
    public DateTimeOffset UsedAt { get; private set; }

    public static UserWorkingContext Create(long userId, long companyId, long? branchId, long? financialPeriodId, DateTimeOffset usedAt) => new()
    {
        UserId = userId,
        WorkingCompanyId = companyId,
        LastBranchId = branchId,
        LastFinancialPeriodId = financialPeriodId,
        UsedAt = usedAt,
    };

    /// <summary>Remembers a choice in this company: the branch and period now in use, and that this is the one used last.</summary>
    public void Remember(long? branchId, long? financialPeriodId, DateTimeOffset usedAt)
    {
        LastBranchId = branchId;
        LastFinancialPeriodId = financialPeriodId;
        UsedAt = usedAt;
    }
}
