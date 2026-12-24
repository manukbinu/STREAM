using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// A price comparison is branch-scoped like the RFQ it is for (docs/adr/0069); its versions, items and offers are company-scoped and name it, and each other, by (id, company), so no row can belong to another
// company's comparison.

internal sealed class PriceComparisonConfiguration : IEntityTypeConfiguration<PriceComparison>
{
    public void Configure(EntityTypeBuilder<PriceComparison> builder)
    {
        builder.ToTable("price_comparisons", table =>
        {
            table.HasCheckConstraint("ck_price_comparisons_status", "status IN ('Draft', 'Completed')");
            table.HasCheckConstraint("ck_price_comparisons_latest_revision", "latest_revision BETWEEN 0 AND 99");
            table.HasCheckConstraint("ck_price_comparisons_closed_as", "closed_as IS NULL OR (closed_as IN ('Finalised', 'NotAccepted') AND status = 'Completed')");
        });

        builder.Property(comparison => comparison.Number).HasMaxLength(DocumentNumbers.MaxPriceComparisonNumberLength).IsRequired();
        builder.Property(comparison => comparison.RfqId).IsRequired();
        builder.Property(comparison => comparison.Status).HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(comparison => comparison.LatestRevision).IsRequired();
        builder.Property(comparison => comparison.ClosedAs).HasConversion<string>().HasMaxLength(12);
        builder.Property(comparison => comparison.CreatedByName).HasMaxLength(PriceComparison.MaxCreatedByName).IsRequired();
        builder.Property(comparison => comparison.Changes).IsRequired();

        builder.HasAlternateKey(comparison => new { comparison.Id, comparison.CompanyId });

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(comparison => new { comparison.RfqId, comparison.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // The number is the company's own, so it is unique in the company whichever branch made it.
        builder.HasIndex(comparison => new { comparison.CompanyId, comparison.Number })
            .IsUnique()
            .HasDatabaseName("ux_price_comparisons_company_number")
            .HasFilter("is_deleted = false");

        // One comparison for an RFQ: what comes after it is its next version, never a second one.
        builder.HasIndex(comparison => comparison.RfqId)
            .IsUnique()
            .HasDatabaseName("ux_price_comparisons_rfq")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class PriceComparisonRevisionConfiguration : IEntityTypeConfiguration<PriceComparisonRevision>
{
    public void Configure(EntityTypeBuilder<PriceComparisonRevision> builder)
    {
        builder.ToTable("price_comparison_revisions", table =>
        {
            table.HasCheckConstraint("ck_price_comparison_revisions_number", "number BETWEEN 0 AND 99");
            table.HasCheckConstraint("ck_price_comparison_revisions_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
            table.HasCheckConstraint("ck_price_comparison_revisions_rates_is_array", "jsonb_typeof(rates) = 'array'");
            table.HasCheckConstraint("ck_price_comparison_revisions_suppliers_is_array", "jsonb_typeof(suppliers) = 'array'");
            table.HasCheckConstraint("ck_price_comparison_revisions_notes_is_array", "jsonb_typeof(notes) = 'array'");

            // Completed as a whole or not at all: who, when, in what currency and what it came to go together.
            table.HasCheckConstraint(
                "ck_price_comparison_revisions_completed",
                "num_nonnulls(completed_at, completed_by, completed_by_name, item_count, offered_count, selected_total) IN (0, 6) AND (completed_at IS NULL OR currency IS NOT NULL)");
        });

        builder.Property(revision => revision.ComparisonId).IsRequired();
        builder.Property(revision => revision.Number).IsRequired();
        builder.Property(revision => revision.Currency).HasMaxLength(Rfq.CurrencyLength);
        builder.Property(revision => revision.RatesJson).HasColumnName("rates").HasColumnType("jsonb").IsRequired();
        builder.Property(revision => revision.Remarks).HasMaxLength(PriceComparisonRevision.MaxRemarks);
        builder.Property(revision => revision.CompletedAt).HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.CompletedByName).HasMaxLength(PriceComparisonRevision.MaxName);
        builder.Property(revision => revision.SuppliersJson).HasColumnName("suppliers").HasColumnType("jsonb").IsRequired();
        builder.Property(revision => revision.NotesJson).HasColumnName("notes").HasColumnType("jsonb").IsRequired();
        builder.Property(revision => revision.SelectedTotal).HasColumnType("numeric(24,3)");

        builder.HasAlternateKey(revision => new { revision.Id, revision.CompanyId });

        builder.HasOne<PriceComparison>()
            .WithMany()
            .HasForeignKey(revision => new { revision.ComparisonId, revision.CompanyId })
            .HasPrincipalKey(comparison => new { comparison.Id, comparison.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(revision => new { revision.ComparisonId, revision.Number })
            .IsUnique()
            .HasDatabaseName("ux_price_comparison_revisions_comparison_number")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class PriceComparisonLineConfiguration : IEntityTypeConfiguration<PriceComparisonLine>
{
    public void Configure(EntityTypeBuilder<PriceComparisonLine> builder)
    {
        builder.ToTable("price_comparison_lines", table =>
        {
            table.HasCheckConstraint("ck_price_comparison_lines_number", "number >= 1");
            table.HasCheckConstraint("ck_price_comparison_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_price_comparison_lines_choice", "choice IN ('Lowest', 'Supplier', 'NotQuoted', 'LeftOut')");
            table.HasCheckConstraint("ck_price_comparison_lines_chosen_supplier", "(choice = 'Supplier') = (chosen_supplier_id IS NOT NULL)");
            table.HasCheckConstraint("ck_price_comparison_lines_outcome", "outcome IS NULL OR outcome IN ('Offered', 'NotQuoted', 'LeftOut')");
        });

        builder.Property(line => line.RevisionId).IsRequired();
        builder.Property(line => line.Number).IsRequired();
        builder.Property(line => line.Key).HasMaxLength(ComparisonKeys.MaxLength).IsRequired();
        builder.Property(line => line.ItemCode).HasMaxLength(OrgText.MaxCode);
        builder.Property(line => line.Description).HasMaxLength(RfqLine.MaxDescription).IsRequired();
        builder.Property(line => line.Specification).HasMaxLength(RfqLine.MaxSpecification);
        builder.Property(line => line.ManufacturerName).HasMaxLength(RfqLine.MaxManufacturerName);
        builder.Property(line => line.PartNumber).HasMaxLength(RfqLine.MaxPartNumber);
        builder.Property(line => line.RequiredDate).HasColumnType("date");
        builder.Property(line => line.Quantity).HasColumnType("numeric(18,3)").IsRequired();
        builder.Property(line => line.UnitCode).HasMaxLength(UnitOfMeasure.MaxCode);
        builder.Property(line => line.Choice).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(line => line.Reason).HasMaxLength(PriceComparisonLine.MaxReason);
        builder.Property(line => line.Outcome).HasConversion<string>().HasMaxLength(10);

        builder.HasAlternateKey(line => new { line.Id, line.CompanyId });

        builder.HasOne<PriceComparisonRevision>()
            .WithMany()
            .HasForeignKey(line => new { line.RevisionId, line.CompanyId })
            .HasPrincipalKey(revision => new { revision.Id, revision.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RfqLine>()
            .WithMany()
            .HasForeignKey(line => new { line.RfqLineId, line.CompanyId })
            .HasPrincipalKey(rfqLine => new { rfqLine.Id, rfqLine.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(line => new { line.ItemId, line.CompanyId })
            .HasPrincipalKey(item => new { item.Id, item.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<UnitOfMeasure>()
            .WithMany()
            .HasForeignKey(line => new { line.UnitId, line.CompanyId })
            .HasPrincipalKey(unit => new { unit.Id, unit.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(line => new { line.ChosenSupplierId, line.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(line => new { line.RevisionId, line.Number })
            .IsUnique()
            .HasDatabaseName("ux_price_comparison_lines_revision_number")
            .HasFilter("is_deleted = false");

        builder.HasIndex(line => new { line.RevisionId, line.Key })
            .IsUnique()
            .HasDatabaseName("ux_price_comparison_lines_revision_key")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class PriceComparisonOfferConfiguration : IEntityTypeConfiguration<PriceComparisonOffer>
{
    public void Configure(EntityTypeBuilder<PriceComparisonOffer> builder)
    {
        builder.ToTable("price_comparison_offers", table =>
        {
            table.HasCheckConstraint("ck_price_comparison_offers_version", "quotation_revision BETWEEN 0 AND 99 AND quotation_line_number >= 1");
            table.HasCheckConstraint("ck_price_comparison_offers_unit_price", "unit_price IS NULL OR unit_price >= 0");
            table.HasCheckConstraint("ck_price_comparison_offers_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
            table.HasCheckConstraint("ck_price_comparison_offers_rate", "rate IS NULL OR rate > 0");
            table.HasCheckConstraint("ck_price_comparison_offers_selected", "NOT is_selected OR (unit_price IS NOT NULL AND currency IS NOT NULL AND rate IS NOT NULL AND price IS NOT NULL AND amount IS NOT NULL)");
            table.HasCheckConstraint("ck_price_comparison_offers_notes_is_array", "jsonb_typeof(notes) = 'array'");
        });

        builder.Property(offer => offer.LineId).IsRequired();
        builder.Property(offer => offer.SupplierId).IsRequired();
        builder.Property(offer => offer.QuotationId).IsRequired();
        builder.Property(offer => offer.QuotationRevision).IsRequired();
        builder.Property(offer => offer.QuotationLineNumber).IsRequired();
        builder.Property(offer => offer.UnitPrice).HasColumnType("numeric(18,4)");
        builder.Property(offer => offer.Currency).HasMaxLength(Rfq.CurrencyLength);
        builder.Property(offer => offer.Rate).HasColumnType("numeric(24,12)");
        builder.Property(offer => offer.Price).HasColumnType("numeric(24,6)");
        builder.Property(offer => offer.Amount).HasColumnType("numeric(18,3)");
        builder.Property(offer => offer.ValidUntil).HasColumnType("date");
        builder.Property(offer => offer.CountryOfOrigin).HasMaxLength(SupplierQuotationLine.MaxCountryOfOrigin);
        builder.Property(offer => offer.OfferedManufacturer).HasMaxLength(SupplierQuotationLine.MaxManufacturerName);
        builder.Property(offer => offer.OfferedPartNumber).HasMaxLength(SupplierQuotationLine.MaxPartNumber);
        builder.Property(offer => offer.Remarks).HasMaxLength(SupplierQuotationLine.MaxRemarks);
        builder.Property(offer => offer.IsLowest).IsRequired();
        builder.Property(offer => offer.IsSelected).IsRequired();
        builder.Property(offer => offer.NotesJson).HasColumnName("notes").HasColumnType("jsonb").IsRequired();

        builder.HasOne<PriceComparisonLine>()
            .WithMany()
            .HasForeignKey(offer => new { offer.LineId, offer.CompanyId })
            .HasPrincipalKey(line => new { line.Id, line.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(offer => new { offer.SupplierId, offer.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierQuotation>()
            .WithMany()
            .HasForeignKey(offer => new { offer.QuotationId, offer.CompanyId })
            .HasPrincipalKey(quotation => new { quotation.Id, quotation.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(offer => new { offer.LineId, offer.SupplierId })
            .IsUnique()
            .HasDatabaseName("ux_price_comparison_offers_line_supplier")
            .HasFilter("is_deleted = false");

        // One supplier is selected for an item: its quantity is not split.
        builder.HasIndex(offer => offer.LineId)
            .IsUnique()
            .HasDatabaseName("ux_price_comparison_offers_line_selected")
            .HasFilter("is_selected AND is_deleted = false");
    }
}
