namespace CompanyERP.SharedKernel.Organization;

/// <summary>
/// Whose data a unit of work may touch. Three states on purpose, so forgetting to set it fails loudly instead of returning
/// nothing (or, worse, everything):
/// <list type="bullet">
/// <item><see cref="Unset"/>: nobody said. Reading or writing company-scoped data throws.</item>
/// <item><see cref="Scoped"/>: one company within which the user works, with the branch and financial period they selected (the working context).</item>
/// <item><see cref="System"/>: background work that legitimately spans companies. It needs a stated, allow-listed reason.</item>
/// </list>
/// </summary>
public enum OrgScopeKind
{
    Unset = 0,
    Scoped = 1,
    System = 2,
}

/// <summary>
/// Which branches of the active company a user may see and use: every one of them (including branches added later), a list, or none.
/// It is what a query sees when no single branch is selected, so a person assigned to two branches never sees a third.
/// </summary>
public sealed class BranchAccess
{
    private readonly long[]? _ids;

    private BranchAccess(long[]? ids) => _ids = ids;

    /// <summary>Every branch of the company, including branches created later.</summary>
    public static BranchAccess All { get; } = new(null);

    /// <summary>No branch at all: branch data is invisible.</summary>
    public static BranchAccess None { get; } = new([]);

    /// <summary>Exactly these branches.</summary>
    public static BranchAccess Only(IEnumerable<long> branchIds)
    {
        var ids = branchIds.Distinct().Order().ToArray();
        return ids.Length == 0 ? None : new BranchAccess(ids);
    }

    public bool IsAll => _ids is null;

    public bool Allows(long branchId) => _ids is null || Array.BinarySearch(_ids, branchId) >= 0;

    /// <summary>The listed branches, as an array a query can use as a parameter. Empty for <see cref="All"/>: check <see cref="IsAll"/> first.</summary>
    public long[] ToArray() => _ids is null ? [] : [.. _ids];
}

/// <summary>Read side of the organizational context, as seen by queries and the write guard.</summary>
public interface IOrgContext
{
    OrgScopeKind Kind { get; }

    long? CompanyId { get; }

    /// <summary>The branch the user selected. Null means none is selected: branch data is then limited to <see cref="BranchAccess"/>.</summary>
    long? BranchId { get; }

    /// <summary>
    /// The financial period new transactions are posted to. It never filters reads (a document can refer to one in another period): it is
    /// where new records go, and the default of a list.
    /// </summary>
    long? FinancialPeriodId { get; }

    /// <summary>The branches the user may use in the active company. Null means it was not stated, and branch data is then refused rather than guessed.</summary>
    BranchAccess? BranchAccess { get; }

    string? SystemReason { get; }
}

/// <summary>A record that belongs to one company. Reads are filtered to the active company and writes are stamped with it.</summary>
public interface ICompanyScoped
{
    long CompanyId { get; }
}

/// <summary>A record made in one branch of a company. Reads are filtered to the selected branch, or to the user's branches when none is selected.</summary>
public interface IBranchScoped : ICompanyScoped
{
    long BranchId { get; }
}

/// <summary>
/// A record that belongs to one financial period of a company. It is stamped with the selected period when inserted and can only be written
/// while that period is open. Implement <see cref="ITransactionDated"/> as well (or <see cref="IPostingChild"/>), so the date can be checked.
/// </summary>
public interface IFinancialPeriodScoped : ICompanyScoped
{
    long FinancialPeriodId { get; }
}

/// <summary>
/// The record <em>is</em> a company (it has none of its own to be scoped to: it is global master data). What the activity log writes about it is filed under its own id as
/// the company, so that it is seen by the people who have the company in their scope and by nobody else; without this, what is said about a company (its name, its tax
/// number, its address) would carry no company at all, and be seen by everyone who may open the log.
/// </summary>
public interface ICompanyRecord;

/// <summary>
/// The record <em>is</em> a branch. What the activity log writes about it is filed under its own id as the branch, so that a person who was given some branches of its
/// company does not read about the others.
/// </summary>
public interface IBranchRecord : ICompanyScoped;

/// <summary>The date a period-scoped record is posted on. It must lie inside the record's financial period.</summary>
public interface ITransactionDated
{
    DateOnly TransactionDate { get; }
}

/// <summary>
/// A period-scoped record with no date of its own (an order line): it is posted on the date of the record it belongs to. The parent may be
/// absent when the line was loaded without it; the period must still be open for the line to change, and the date is then the parent's to
/// check when the parent itself is saved.
/// </summary>
public interface IPostingChild
{
    ITransactionDated? PostingParent { get; }
}

/// <summary>
/// The reasons background work may run across companies. A reason is a conscious, reviewable decision: add one here, not at the
/// call site.
/// </summary>
public static class SystemScopeReasons
{
    public const string OutboxDispatcher = "outbox-dispatcher";
    public const string Migrator = "db-migrator";
    public const string ActivityRecorder = "activity-recorder";
    public const string AuditIngestion = "audit-ingestion";
    public const string HealthCheck = "health-check";
    public const string Maintenance = "maintenance";

    /// <summary>The worker that has the AI service read a customer's file for an RFQ import, across companies and branches (docs/adr/0051).</summary>
    public const string RfqAiReading = "rfq-ai-reading";

    /// <summary>
    /// The worker that files the suppliers' replies from the organization's one mailbox: only the search for the RFQ a mail belongs to runs across companies; what is then written is written in that RFQ's
    /// own company and branch (docs/adr/0066).
    /// </summary>
    public const string SupplierReplies = "supplier-replies";

    public static IReadOnlySet<string> Allowed { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        OutboxDispatcher,
        Migrator,
        ActivityRecorder,
        AuditIngestion,
        HealthCheck,
        Maintenance,
        RfqAiReading,
        SupplierReplies,
    };
}

/// <summary>
/// The mutable organizational context of one scope (one request, or one background job). A request middleware sets it from the
/// validated company, branch and period headers; background jobs set <see cref="SetSystem"/>.
/// </summary>
public sealed class OrgContext : IOrgContext
{
    public OrgScopeKind Kind { get; private set; } = OrgScopeKind.Unset;

    public long? CompanyId { get; private set; }

    public long? BranchId { get; private set; }

    public long? FinancialPeriodId { get; private set; }

    public BranchAccess? BranchAccess { get; private set; }

    public string? SystemReason { get; private set; }

    /// <param name="companyId">The company the user works in.</param>
    /// <param name="branchId">The selected branch, if any.</param>
    /// <param name="financialPeriodId">The selected financial period, if any.</param>
    /// <param name="branches">
    /// Which branches the user may use in this company. Say it whenever branch data may be read without a branch selected; when it is
    /// left out, that read is refused instead of returning everything or nothing.
    /// </param>
    public void SetScoped(long companyId, long? branchId = null, long? financialPeriodId = null, BranchAccess? branches = null)
    {
        if (branchId is { } selected && branches is not null && !branches.Allows(selected))
        {
            throw new ArgumentException($"Branch {selected} is not one of the branches the user may use.", nameof(branchId));
        }

        Kind = OrgScopeKind.Scoped;
        CompanyId = companyId;
        BranchId = branchId;
        FinancialPeriodId = financialPeriodId;
        BranchAccess = branches;
        SystemReason = null;
    }

    public void SetSystem(string reason)
    {
        if (!SystemScopeReasons.Allowed.Contains(reason))
        {
            throw new ArgumentException($"'{reason}' is not an allowed system scope reason. Add it to SystemScopeReasons in a reviewed change.", nameof(reason));
        }

        Kind = OrgScopeKind.System;
        CompanyId = null;
        BranchId = null;
        FinancialPeriodId = null;
        BranchAccess = null;
        SystemReason = reason;
    }
}

/// <summary>Scoped data was touched while the working context was missing a part it needs: the company, or the branch, branches or financial period.</summary>
public sealed class OrgContextNotSetException : InvalidOperationException
{
    public OrgContextNotSetException()
        : base("The organizational context is not set. Company-scoped data cannot be read or written without an active company, or an explicit system scope.")
    {
    }

    public OrgContextNotSetException(string message)
        : base(message)
    {
    }
}

/// <summary>A write tried to cross a company, branch or period boundary.</summary>
public sealed class OrgScopeViolationException(string message) : Exception(message);
