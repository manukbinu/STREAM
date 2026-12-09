using CompanyERP.Administration.Domain.Financial;
using CompanyERP.Administration.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class FinancialPeriodConfiguration : IEntityTypeConfiguration<FinancialPeriod>
{
    public void Configure(EntityTypeBuilder<FinancialPeriod> builder)
    {
        // A period ends on or after the day it starts (a period of one day is a period). (The exclusion constraint that keeps one company's live periods from overlapping,
        // ex_financial_periods_no_overlap, is written in the migration: EF Core has no way to say it.)
        builder.ToTable("financial_periods", table =>
        {
            table.HasCheckConstraint("ck_financial_periods_dates", "end_date >= start_date");
            table.HasCheckConstraint("ck_financial_periods_sequence", "sequence_number >= 1");
            table.HasCheckConstraint("ck_financial_periods_status", "status IN ('Draft', 'Open', 'Closed', 'Locked')");
        });

        builder.Property(period => period.FinancialYearId).IsRequired();
        builder.Property(period => period.SequenceNumber).IsRequired();
        builder.Property(period => period.Code).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(period => period.NormalizedCode).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(period => period.Name).HasMaxLength(OrgText.MaxName).IsRequired();

        // Calendar dates, not moments: a transaction's date is compared with them directly, with no time zone to get wrong.
        builder.Property(period => period.StartDate).HasColumnType("date").IsRequired();
        builder.Property(period => period.EndDate).HasColumnType("date").IsRequired();

        // The status is stored as text by the platform (it fixes how the period table is read, see ErpDbContext), so it is not configured here.
        builder.Property(period => period.IsActive).IsRequired();
        builder.Property(period => period.StatusChangedAt).HasColumnType("timestamp with time zone");
        builder.Property(period => period.StatusChangedByName).HasMaxLength(200);

        // (financial_year_id, company_id) -> the year's (id, company_id): a period can never sit in another company's year, whatever wrote the row. The key (id, company_id)
        // of the period itself, which period-scoped tables refer to, is added by the platform.
        builder.HasOne<FinancialYear>()
            .WithMany()
            .HasForeignKey(period => new { period.FinancialYearId, period.CompanyId })
            .HasPrincipalKey(year => new { year.Id, year.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // Within its year the code, and the number, are unique among live periods. The code whatever the case.
        builder.HasIndex(period => new { period.FinancialYearId, period.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_financial_periods_financial_year_id_normalized_code")
            .HasFilter("is_deleted = false");

        builder.HasIndex(period => new { period.FinancialYearId, period.SequenceNumber })
            .IsUnique()
            .HasDatabaseName("ux_financial_periods_financial_year_id_sequence_number")
            .HasFilter("is_deleted = false");
    }
}
