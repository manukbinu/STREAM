using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class FinancialYearConfiguration : IEntityTypeConfiguration<FinancialYear>
{
    public void Configure(EntityTypeBuilder<FinancialYear> builder)
    {
        // A year ends after it starts. (The exclusion constraint that keeps one company's live years from overlapping, ex_financial_years_no_overlap, is written in the
        // migration: EF Core has no way to say it.)
        builder.ToTable("financial_years", table =>
        {
            table.HasCheckConstraint("ck_financial_years_dates", "end_date > start_date");
            table.HasCheckConstraint("ck_financial_years_status", "status IN ('Draft', 'Open', 'Closed', 'Locked')");
        });

        builder.Property(year => year.Code).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(year => year.NormalizedCode).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(year => year.Name).HasMaxLength(OrgText.MaxName).IsRequired();

        // Calendar dates, not moments: a transaction's date is compared with them directly, with no time zone to get wrong.
        builder.Property(year => year.StartDate).HasColumnType("date").IsRequired();
        builder.Property(year => year.EndDate).HasColumnType("date").IsRequired();

        builder.Property(year => year.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(year => year.IsActive).IsRequired();
        builder.Property(year => year.StatusChangedAt).HasColumnType("timestamp with time zone");
        builder.Property(year => year.StatusChangedByName).HasMaxLength(200);

        // company_id (its column, its index and its filter) comes from CompanyEntity through the platform, which stamps it when the row is inserted. Like a branch, it has no
        // foreign key to companies: what a year's company may be is decided by the context middleware (the person works in it), the write guard (a new row names no other
        // company) and the company filter (every read stays inside it).
        // The key the periods of the year refer to: a period names its year and its company, so it can never sit in another company's year.
        builder.HasAlternateKey(year => new { year.Id, year.CompanyId }).HasName("ak_financial_years_id_company_id");

        // The code is unique within its company among live years, whatever the case. A deleted year's code can be used again.
        builder.HasIndex(year => new { year.CompanyId, year.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_financial_years_company_id_normalized_code")
            .HasFilter("is_deleted = false");
    }
}
