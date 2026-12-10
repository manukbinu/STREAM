using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.SharedKernel.Entities;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Persistence.Tests.Support;

// A tiny model in its own schema (infra_test), just to exercise the platform conventions on real PostgreSQL.

[ActivityScope("Testing", "Basic")]
public sealed class Note : AuditableEntity, IHasAuditLabel
{
    public string Title { get; set; } = string.Empty;

    public string? Body { get; set; }

    [SensitiveData]
    public string? Secret { get; set; }

    public string AuditLabel => Title;
}

/// <summary>A record a business rule forbids restoring.</summary>
public sealed class PinnedNote : AuditableEntity
{
    public string Title { get; set; } = string.Empty;

    protected override Result CanBeRestored() => Result.Failure(Error.BusinessRule("note.pinned", "A pinned note cannot be restored."));
}

[NotAudited]
public sealed class Scratch : AuditableEntity
{
    public string Text { get; set; } = string.Empty;
}

/// <summary>Company data that belongs to neither a branch nor a period (<see cref="CompanyEntity"/>).</summary>
public sealed class Customer : CompanyEntity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Tests (and background jobs) name the company in the entity itself; request code never does.</summary>
    public Customer InCompany(long companyId)
    {
        CompanyId = companyId;
        return this;
    }

    /// <summary>Tests need to point a stub at an existing row; production code never sets an id.</summary>
    public Customer WithId(long id)
    {
        Id = id;
        return this;
    }
}

/// <summary>
/// A company, in the test model: global master data (it belongs to no company, it is one), which the activity log files under its own id as it does Administration's companies
/// (<see cref="ICompanyRecord"/>). The write guard reads it to tell a company that is being made in a save from one that exists.
/// </summary>
[ActivityScope("Testing", "Basic")]
public sealed class TestCompany : AuditableEntity, IHasAuditLabel, ICompanyRecord
{
    public string Name { get; set; } = string.Empty;

    public string AuditLabel => Name;
}

/// <summary>The table branch-scoped rows refer to (Administration's <c>branches</c>, in a real service).</summary>
[ActivityScope("Testing", "Basic")]
public sealed class TestBranch : CompanyEntity, IHasAuditLabel
{
    public string Code { get; set; } = string.Empty;

    public string AuditLabel => Code;

    public static TestBranch Create(long companyId, long id, string? code = null) =>
        new() { CompanyId = companyId, Id = id, Code = code ?? $"B{id}" };
}

/// <summary>
/// The table period-scoped rows refer to (Administration's <c>financial_periods</c>, in a real service): it implements what the platform reads, and
/// closes, locks and reopens itself by raising a named activity, so a status can never change without its entry in the activity log.
/// </summary>
[ActivityScope("Testing", "Basic")]
public sealed class TestFinancialPeriod : CompanyEntity, IFinancialPeriodRecord, IHasAuditLabel
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    [RecordedByActivity]
    public FinancialPeriodStatus Status { get; private set; }

    public bool IsActive { get; set; } = true;

    public string AuditLabel => Name;

    public static TestFinancialPeriod Create(
        long companyId, long id, string name, DateOnly start, DateOnly end, FinancialPeriodStatus status = FinancialPeriodStatus.Open, bool active = true) =>
        new() { CompanyId = companyId, Id = id, Code = name.Replace(' ', '-'), Name = name, StartDate = start, EndDate = end, Status = status, IsActive = active };

    public void Close() => Change(FinancialPeriodStatus.Closed, "ClosePeriod", $"Closed period '{Name}'");

    public void Lock() => Change(FinancialPeriodStatus.Locked, "LockPeriod", $"Locked period '{Name}'");

    public void Reopen(string reason) => Change(FinancialPeriodStatus.Open, "ReopenPeriod", $"Reopened period '{Name}'", new { reason });

    private void Change(FinancialPeriodStatus to, string activity, string description, object? details = null)
    {
        var from = Status;
        Status = to;
        Raise(activity, description, new { status = from }, new { status = to }, details, financialPeriodId: Id);
    }
}

/// <summary>Branch data: made in one branch, posted to no period.</summary>
public sealed class Ticket : BranchEntity
{
    public string Subject { get; set; } = string.Empty;

    /// <summary>Background jobs and tests name where a row belongs; request code never does.</summary>
    public Ticket In(long companyId, long branchId)
    {
        CompanyId = companyId;
        BranchId = branchId;
        return this;
    }
}

/// <summary>A transaction: made in a branch, posted to a financial period on a date. The paid amount is settlement data and may change after the period closes.</summary>
[ActivityScope("Testing", "Basic")]
public sealed class Receipt : BranchFinancialPeriodEntity, ITransactionDated
{
    public DateOnly Date { get; set; }

    public decimal Amount { get; set; }

    [SettlementData]
    public decimal PaidAmount { get; set; }

    public DateOnly TransactionDate => Date;

    /// <summary>Background jobs and tests name where a row belongs; request code never does.</summary>
    public Receipt In(long companyId, long branchId, long periodId)
    {
        CompanyId = companyId;
        BranchId = branchId;
        FinancialPeriodId = periodId;
        return this;
    }
}

/// <summary>A line of a receipt: no date of its own, it is posted on the date of its receipt.</summary>
public sealed class ReceiptLine : BranchFinancialPeriodEntity, IPostingChild
{
    public long ReceiptId { get; set; }

    public Receipt Receipt { get; set; } = null!;

    public string Item { get; set; } = string.Empty;

    public ITransactionDated? PostingParent => Receipt;

    public ReceiptLine In(long companyId, long branchId, long periodId)
    {
        CompanyId = companyId;
        BranchId = branchId;
        FinancialPeriodId = periodId;
        return this;
    }
}

/// <summary>Period data with no branch: a voucher of the company, posted to a period.</summary>
public sealed class Voucher : FinancialPeriodEntity, ITransactionDated
{
    public DateOnly Date { get; set; }

    public DateOnly TransactionDate => Date;
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> options, IOrgContext orgContext)
    : ErpDbContext(options, orgContext)
{
    public const string SchemaName = "infra_test";

    protected override string Schema => SchemaName;

    protected override Type BranchEntityType => typeof(TestBranch);

    protected override Type FinancialPeriodEntityType => typeof(TestFinancialPeriod);

    public DbSet<Note> Notes => Set<Note>();

    public DbSet<PinnedNote> PinnedNotes => Set<PinnedNote>();

    public DbSet<Scratch> Scratches => Set<Scratch>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<TestCompany> Companies => Set<TestCompany>();

    public DbSet<TestBranch> Branches => Set<TestBranch>();

    public DbSet<TestFinancialPeriod> Periods => Set<TestFinancialPeriod>();

    public DbSet<Ticket> Tickets => Set<Ticket>();

    public DbSet<Receipt> Receipts => Set<Receipt>();

    public DbSet<ReceiptLine> ReceiptLines => Set<ReceiptLine>();

    public DbSet<Voucher> Vouchers => Set<Voucher>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<Note>(note =>
        {
            note.ToTable("notes");
            note.Property(n => n.Title).HasMaxLength(200).IsRequired();
        });
        modelBuilder.Entity<PinnedNote>().ToTable("pinned_notes");
        modelBuilder.Entity<Scratch>().ToTable("scratches");
        modelBuilder.Entity<Customer>().ToTable("customers");
        modelBuilder.Entity<TestCompany>().ToTable("companies");
        modelBuilder.Entity<TestBranch>().ToTable("branches");
        modelBuilder.Entity<TestFinancialPeriod>(period =>
        {
            period.ToTable("financial_periods");
            period.Property(p => p.Code).HasMaxLength(64).IsRequired();
            period.Property(p => p.Name).HasMaxLength(200).IsRequired();
        });
        modelBuilder.Entity<Ticket>().ToTable("tickets");
        modelBuilder.Entity<Receipt>().ToTable("receipts");
        modelBuilder.Entity<ReceiptLine>(line =>
        {
            line.ToTable("receipt_lines");
            line.HasOne(l => l.Receipt).WithMany().HasForeignKey(l => l.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Voucher>().ToTable("vouchers");

        base.OnModelCreating(modelBuilder);
    }
}
