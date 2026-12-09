namespace CompanyERP.SharedKernel.Organization;

/// <summary>
/// Whose data a unit of work may touch. Three states on purpose, so forgetting to set it fails loudly instead of returning
/// nothing (or, worse, everything):
/// <list type="bullet">
/// <item><see cref="Unset"/>: nobody said. Reading or writing company-scoped data throws.</item>
/// <item><see cref="Scoped"/>: one company and, optionally, one branch within it (the user's active context).</item>
/// <item><see cref="System"/>: background work that legitimately spans companies. It needs a stated, allow-listed reason.</item>
/// </list>
/// </summary>
public enum OrgScopeKind
{
    Unset = 0,
    Scoped = 1,
    System = 2,
}

/// <summary>Read side of the organizational context, as seen by queries and the write guard.</summary>
public interface IOrgContext
{
    OrgScopeKind Kind { get; }

    long? CompanyId { get; }

    /// <summary>The active branch. Null means "every branch of the company".</summary>
    long? BranchId { get; }

    string? SystemReason { get; }
}

/// <summary>A record that belongs to one company. Reads are filtered to the active company and writes are stamped with it.</summary>
public interface ICompanyScoped
{
    long CompanyId { get; }
}

/// <summary>A record that belongs to a company and optionally to one of its branches (null means company-wide).</summary>
public interface IBranchScoped : ICompanyScoped
{
    long? BranchId { get; }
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

    public static IReadOnlySet<string> Allowed { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        OutboxDispatcher,
        Migrator,
        ActivityRecorder,
        AuditIngestion,
        HealthCheck,
        Maintenance,
    };
}

/// <summary>
/// The mutable organizational context of one scope (one request, or one background job). A request middleware sets it from the
/// validated company and branch headers; background jobs set <see cref="SetSystem"/>.
/// </summary>
public sealed class OrgContext : IOrgContext
{
    public OrgScopeKind Kind { get; private set; } = OrgScopeKind.Unset;

    public long? CompanyId { get; private set; }

    public long? BranchId { get; private set; }

    public string? SystemReason { get; private set; }

    public void SetScoped(long companyId, long? branchId = null)
    {
        Kind = OrgScopeKind.Scoped;
        CompanyId = companyId;
        BranchId = branchId;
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
        SystemReason = reason;
    }
}

/// <summary>Company-scoped data was touched while no organizational context was set.</summary>
public sealed class OrgContextNotSetException : InvalidOperationException
{
    public OrgContextNotSetException()
        : base("The organizational context is not set. Company-scoped data cannot be read or written without an active company, or an explicit system scope.")
    {
    }
}

/// <summary>A write tried to cross a company or branch boundary.</summary>
public sealed class OrgScopeViolationException(string message) : Exception(message);
