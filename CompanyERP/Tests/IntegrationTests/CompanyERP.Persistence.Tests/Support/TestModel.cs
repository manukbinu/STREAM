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

public sealed class Customer : AuditableEntity, ICompanyScoped
{
    public long CompanyId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Tests need to point a stub at an existing row; production code never sets an id.</summary>
    public Customer WithId(long id)
    {
        Id = id;
        return this;
    }
}

public sealed class Ticket : AuditableEntity, IBranchScoped
{
    public long CompanyId { get; set; }

    public long? BranchId { get; set; }

    public string Subject { get; set; } = string.Empty;
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> options, IOrgContext orgContext)
    : ErpDbContext(options, orgContext)
{
    public const string SchemaName = "infra_test";

    protected override string Schema => SchemaName;

    public DbSet<Note> Notes => Set<Note>();

    public DbSet<PinnedNote> PinnedNotes => Set<PinnedNote>();

    public DbSet<Scratch> Scratches => Set<Scratch>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Ticket> Tickets => Set<Ticket>();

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
        modelBuilder.Entity<Ticket>().ToTable("tickets");

        base.OnModelCreating(modelBuilder);
    }
}
