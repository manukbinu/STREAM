using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// A cost sheet is branch-scoped like the RFQ and the price comparison it is for (docs/adr/0070); its versions, items and charges are company-scoped and name it by (id, company), so no row can belong to another
// company's cost sheet. The database checks what a person must be able to rely on: every row and every sum adds up.

internal sealed class CostSheetConfiguration : IEntityTypeConfiguration<CostSheet>
{
    public void Configure(EntityTypeBuilder<CostSheet> builder)
    {
        builder.ToTable("cost_sheets", table =>
        {
            table.HasCheckConstraint("ck_cost_sheets_status", "status IN ('Draft', 'Submitted', 'Returned', 'Approved')");
            table.HasCheckConstraint("ck_cost_sheets_latest_revision", "latest_revision BETWEEN 0 AND 99");
            table.HasCheckConstraint("ck_cost_sheets_approver", "status = 'Draft' OR (approver_role_id IS NOT NULL AND approver_role_name IS NOT NULL)");
            table.HasCheckConstraint("ck_cost_sheets_return_reason", "status <> 'Returned' OR return_reason IS NOT NULL");
            table.HasCheckConstraint("ck_cost_sheets_closed_as", "closed_as IS NULL OR (closed_as IN ('Finalised', 'NotAccepted') AND status = 'Approved')");
        });

        builder.Property(sheet => sheet.Number).HasMaxLength(DocumentNumbers.MaxCostSheetNumberLength).IsRequired();
        builder.Property(sheet => sheet.RfqId).IsRequired();
        builder.Property(sheet => sheet.ComparisonId).IsRequired();
        builder.Property(sheet => sheet.Status).HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(sheet => sheet.LatestRevision).IsRequired();
        builder.Property(sheet => sheet.ApproverRoleName).HasMaxLength(RfqSettings.MaxRoleName);
        builder.Property(sheet => sheet.ReturnReason).HasMaxLength(CostSheet.MaxReturnReason);
        builder.Property(sheet => sheet.ClosedAs).HasConversion<string>().HasMaxLength(12);
        builder.Property(sheet => sheet.StatusChangedAt).HasColumnType("timestamp with time zone");
        builder.Property(sheet => sheet.StatusChangedByName).HasMaxLength(CostSheet.MaxCreatedByName);
        builder.Property(sheet => sheet.CreatedByName).HasMaxLength(CostSheet.MaxCreatedByName).IsRequired();
        builder.Property(sheet => sheet.Changes).IsRequired();

        builder.HasAlternateKey(sheet => new { sheet.Id, sheet.CompanyId });

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(sheet => new { sheet.RfqId, sheet.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PriceComparison>()
            .WithMany()
            .HasForeignKey(sheet => new { sheet.ComparisonId, sheet.CompanyId })
            .HasPrincipalKey(comparison => new { comparison.Id, comparison.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // The number is the company's own, so it is unique in the company whichever branch made it.
        builder.HasIndex(sheet => new { sheet.CompanyId, sheet.Number })
            .IsUnique()
            .HasDatabaseName("ux_cost_sheets_company_number")
            .HasFilter("is_deleted = false");

        // One cost sheet for an RFQ: what comes after it is its next version, never a second one.
        builder.HasIndex(sheet => sheet.RfqId)
            .IsUnique()
            .HasDatabaseName("ux_cost_sheets_rfq")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class CostSheetRevisionConfiguration : IEntityTypeConfiguration<CostSheetRevision>
{
    public void Configure(EntityTypeBuilder<CostSheetRevision> builder)
    {
        builder.ToTable("cost_sheet_revisions", table =>
        {
            table.HasCheckConstraint("ck_cost_sheet_revisions_number", "number BETWEEN 0 AND 99");
            table.HasCheckConstraint("ck_cost_sheet_revisions_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
            table.HasCheckConstraint("ck_cost_sheet_revisions_profit_percent", "profit_percent IS NULL OR profit_percent BETWEEN 0 AND 1000");
            table.HasCheckConstraint("ck_cost_sheet_revisions_item_profits_is_array", "jsonb_typeof(item_profits) = 'array'");
            table.HasCheckConstraint("ck_cost_sheet_revisions_rates_is_array", "jsonb_typeof(rates) = 'array'");
            table.HasCheckConstraint("ck_cost_sheet_revisions_notes_is_array", "jsonb_typeof(notes) = 'array'");

            // Submitted as a whole or not at all: who, when, in what currency and what it came to go together, and the sum is right.
            table.HasCheckConstraint(
                "ck_cost_sheet_revisions_submitted",
                "num_nonnulls(submitted_at, submitted_by, submitted_by_name, item_count, offered_count, cost_total, charges_total, profit_total, total) IN (0, 9) AND (submitted_at IS NULL OR (currency IS NOT NULL AND profit_percent IS NOT NULL))");
            table.HasCheckConstraint("ck_cost_sheet_revisions_total", "total IS NULL OR cost_total + charges_total + profit_total = total");
            table.HasCheckConstraint("ck_cost_sheet_revisions_approved", "num_nonnulls(approved_at, approved_by, approved_by_name) IN (0, 3) AND (approved_at IS NULL OR submitted_at IS NOT NULL)");
        });

        builder.Property(revision => revision.CostSheetId).IsRequired();
        builder.Property(revision => revision.Number).IsRequired();
        builder.Property(revision => revision.Currency).HasMaxLength(Rfq.CurrencyLength);
        builder.Property(revision => revision.ProfitPercent).HasColumnType("numeric(7,3)");
        builder.Property(revision => revision.ItemProfitsJson).HasColumnName("item_profits").HasColumnType("jsonb").IsRequired();
        builder.Property(revision => revision.RatesJson).HasColumnName("rates").HasColumnType("jsonb").IsRequired();
        builder.Property(revision => revision.Remarks).HasMaxLength(CostSheetRevision.MaxRemarks);
        builder.Property(revision => revision.SubmittedAt).HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.SubmittedByName).HasMaxLength(CostSheetRevision.MaxName);
        builder.Property(revision => revision.CostTotal).HasColumnType("numeric(24,3)");
        builder.Property(revision => revision.ChargesTotal).HasColumnType("numeric(24,3)");
        builder.Property(revision => revision.ProfitTotal).HasColumnType("numeric(24,3)");
        builder.Property(revision => revision.Total).HasColumnType("numeric(24,3)");
        builder.Property(revision => revision.NotesJson).HasColumnName("notes").HasColumnType("jsonb").IsRequired();
        builder.Property(revision => revision.ApprovedAt).HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.ApprovedByName).HasMaxLength(CostSheetRevision.MaxName);

        builder.HasAlternateKey(revision => new { revision.Id, revision.CompanyId });

        builder.HasOne<CostSheet>()
            .WithMany()
            .HasForeignKey(revision => new { revision.CostSheetId, revision.CompanyId })
            .HasPrincipalKey(sheet => new { sheet.Id, sheet.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(revision => new { revision.CostSheetId, revision.Number })
            .IsUnique()
            .HasDatabaseName("ux_cost_sheet_revisions_cost_sheet_number")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class CostSheetLineConfiguration : IEntityTypeConfiguration<CostSheetLine>
{
    public void Configure(EntityTypeBuilder<CostSheetLine> builder)
    {
        builder.ToTable("cost_sheet_lines", table =>
        {
            table.HasCheckConstraint("ck_cost_sheet_lines_number", "number >= 1");
            table.HasCheckConstraint("ck_cost_sheet_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_cost_sheet_lines_outcome", "outcome IN ('Offered', 'NotQuoted')");

            // Offered with all of its price or not quoted with none of it, and what it is offered at adds up.
            table.HasCheckConstraint(
                "ck_cost_sheet_lines_price",
                "num_nonnulls(supplier_id, unit_cost, cost, own_charges, shared_charges, profit_percent, profit, unit_price, amount) = CASE WHEN outcome = 'Offered' THEN 9 ELSE 0 END");
            table.HasCheckConstraint("ck_cost_sheet_lines_adds_up", "amount IS NULL OR (cost + own_charges + shared_charges + profit = amount AND cost >= 0 AND own_charges >= 0 AND shared_charges >= 0 AND profit >= 0)");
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
        builder.Property(line => line.Outcome).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(line => line.UnitCost).HasColumnType("numeric(24,6)");
        builder.Property(line => line.NotLowest).IsRequired();
        builder.Property(line => line.Reason).HasMaxLength(PriceComparisonLine.MaxReason);
        builder.Property(line => line.Cost).HasColumnType("numeric(18,3)");
        builder.Property(line => line.OwnCharges).HasColumnType("numeric(18,3)");
        builder.Property(line => line.SharedCharges).HasColumnType("numeric(18,3)");
        builder.Property(line => line.ProfitPercent).HasColumnType("numeric(7,3)");
        builder.Property(line => line.Profit).HasColumnType("numeric(18,3)");
        builder.Property(line => line.UnitPrice).HasColumnType("numeric(18,4)");
        builder.Property(line => line.Amount).HasColumnType("numeric(18,3)");

        builder.HasOne<CostSheetRevision>()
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
            .HasForeignKey(line => new { line.SupplierId, line.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(line => new { line.RevisionId, line.Number })
            .IsUnique()
            .HasDatabaseName("ux_cost_sheet_lines_revision_number")
            .HasFilter("is_deleted = false");

        builder.HasIndex(line => new { line.RevisionId, line.Key })
            .IsUnique()
            .HasDatabaseName("ux_cost_sheet_lines_revision_key")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class CostSheetChargeConfiguration : IEntityTypeConfiguration<CostSheetCharge>
{
    public void Configure(EntityTypeBuilder<CostSheetCharge> builder)
    {
        builder.ToTable("cost_sheet_charges", table =>
        {
            table.HasCheckConstraint("ck_cost_sheet_charges_position", "position >= 1");
            table.HasCheckConstraint("ck_cost_sheet_charges_basis", "basis IN ('Amount', 'Percentage')");
            table.HasCheckConstraint("ck_cost_sheet_charges_value", "value >= 0 AND (basis = 'Amount' OR value <= 1000)");
            table.HasCheckConstraint("ck_cost_sheet_charges_currency", "(basis = 'Amount') = (currency IS NOT NULL) AND (currency IS NULL OR currency ~ '^[A-Z]{3}$')");
            table.HasCheckConstraint("ck_cost_sheet_charges_settled", "(rate IS NULL OR rate > 0) AND (amount IS NULL OR (amount >= 0 AND type_name IS NOT NULL))");
        });

        builder.Property(charge => charge.RevisionId).IsRequired();
        builder.Property(charge => charge.ItemKey).HasMaxLength(ComparisonKeys.MaxLength);
        builder.Property(charge => charge.Position).IsRequired();
        builder.Property(charge => charge.ChargeTypeId).IsRequired();
        builder.Property(charge => charge.Description).HasMaxLength(CostSheetCharge.MaxDescription);
        builder.Property(charge => charge.Basis).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(charge => charge.Value).HasColumnType("numeric(19,4)").IsRequired();
        builder.Property(charge => charge.Currency).HasMaxLength(Rfq.CurrencyLength);
        builder.Property(charge => charge.TypeName).HasMaxLength(ChargeType.MaxName);
        builder.Property(charge => charge.Rate).HasColumnType("numeric(24,12)");
        builder.Property(charge => charge.Amount).HasColumnType("numeric(18,3)");

        builder.HasOne<CostSheetRevision>()
            .WithMany()
            .HasForeignKey(charge => new { charge.RevisionId, charge.CompanyId })
            .HasPrincipalKey(revision => new { revision.Id, revision.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ChargeType>()
            .WithMany()
            .HasForeignKey(charge => new { charge.ChargeTypeId, charge.CompanyId })
            .HasPrincipalKey(type => new { type.Id, type.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // The charges for the whole RFQ name no item, and are numbered among themselves like those of an item.
        builder.HasIndex(charge => new { charge.RevisionId, charge.ItemKey, charge.Position })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasDatabaseName("ux_cost_sheet_charges_revision_item_position")
            .HasFilter("is_deleted = false");
    }
}
