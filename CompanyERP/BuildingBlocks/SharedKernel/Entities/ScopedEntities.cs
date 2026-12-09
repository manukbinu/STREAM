using CompanyERP.SharedKernel.Organization;

namespace CompanyERP.SharedKernel.Entities;

// The base entities of the table standard. A table takes the one that matches what it is, and gets its columns, keys, indexes,
// stamping and write guards from the platform (ErpDbContext, ErpSaveChangesInterceptor): nobody writes a company, branch or
// financial period column by hand. Global master, security and technical data uses AuditableEntity and carries none of them.
//
// The setters are protected on purpose. The platform stamps the values from the validated working context when a row is
// inserted, never from a request, and refuses to change them afterwards. A background job that must name them does so in
// the entity's own constructor.

/// <summary>Data that belongs to a company but not to a branch or a period: its branches, its financial years, its settings.</summary>
public abstract class CompanyEntity : AuditableEntity, ICompanyScoped
{
    public long CompanyId { get; protected set; }
}

/// <summary>Records made in one branch of a company.</summary>
public abstract class BranchEntity : CompanyEntity, IBranchScoped
{
    public long BranchId { get; protected set; }
}

/// <summary>
/// Records that belong to one financial period of a company. State the date they are posted on with <see cref="ITransactionDated"/>,
/// or name the record that does with <see cref="IPostingChild"/>.
/// </summary>
public abstract class FinancialPeriodEntity : CompanyEntity, IFinancialPeriodScoped
{
    public long FinancialPeriodId { get; protected set; }
}

/// <summary>Transactions made in one branch and posted to one financial period: purchase orders, stock movements, journal entries.</summary>
public abstract class BranchFinancialPeriodEntity : BranchEntity, IFinancialPeriodScoped
{
    public long FinancialPeriodId { get; protected set; }
}
