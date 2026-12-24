using CompanyERP.Administration.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// The three lists of Operations are branch-scoped: their company_id and branch_id, the foreign key and the filters come from the platform.
// Each has the key (id, company_id), so what refers to an entry can say it is one of its own company. A name is unique within its branch
// among live rows; whether it must also be unique across the company depends on the company's setting, which the handlers decide.

internal sealed class PaymentScheduleConfiguration : IEntityTypeConfiguration<PaymentSchedule>
{
    public void Configure(EntityTypeBuilder<PaymentSchedule> builder)
    {
        builder.ToTable("payment_schedules", table => table.HasCheckConstraint("ck_payment_schedules_days", "days >= 0 AND days <= 365"));

        builder.Property(schedule => schedule.Name).HasMaxLength(PaymentSchedule.MaxName).IsRequired();
        builder.Property(schedule => schedule.NormalizedName).HasMaxLength(PaymentSchedule.MaxName).IsRequired();
        builder.Property(schedule => schedule.ShortName).HasMaxLength(PaymentSchedule.MaxShortName).IsRequired();
        builder.Property(schedule => schedule.NormalizedShortName).HasMaxLength(PaymentSchedule.MaxShortName).IsRequired();
        builder.Property(schedule => schedule.Days).IsRequired();
        builder.Property(schedule => schedule.IsActive).IsRequired();

        builder.HasAlternateKey(schedule => new { schedule.Id, schedule.CompanyId });

        builder.HasIndex(schedule => new { schedule.CompanyId, schedule.BranchId, schedule.NormalizedName })
            .IsUnique()
            .HasDatabaseName("ux_payment_schedules_branch_name")
            .HasFilter("is_deleted = false");

        builder.HasIndex(schedule => new { schedule.CompanyId, schedule.BranchId, schedule.NormalizedShortName })
            .IsUnique()
            .HasDatabaseName("ux_payment_schedules_branch_short_name")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class TermsAndConditionsConfiguration : IEntityTypeConfiguration<TermsAndConditions>
{
    public void Configure(EntityTypeBuilder<TermsAndConditions> builder)
    {
        builder.ToTable("terms_and_conditions", table => table.HasCheckConstraint("ck_terms_and_conditions_applies_to", "applies_to IN ('customer', 'supplier', 'both')"));

        builder.Property(terms => terms.Title).HasMaxLength(TermsAndConditions.MaxTitle).IsRequired();
        builder.Property(terms => terms.NormalizedTitle).HasMaxLength(TermsAndConditions.MaxTitle).IsRequired();
        builder.Property(terms => terms.Body).HasMaxLength(TermsAndConditions.MaxBody).IsRequired();
        builder.Property(terms => terms.AppliesTo).HasMaxLength(TermsAndConditions.MaxAppliesTo).IsRequired();
        builder.Property(terms => terms.IsActive).IsRequired();

        builder.HasAlternateKey(terms => new { terms.Id, terms.CompanyId });

        builder.HasIndex(terms => new { terms.CompanyId, terms.BranchId, terms.NormalizedTitle })
            .IsUnique()
            .HasDatabaseName("ux_terms_and_conditions_branch_title")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class DocumentTypeConfiguration : IEntityTypeConfiguration<DocumentType>
{
    public void Configure(EntityTypeBuilder<DocumentType> builder)
    {
        builder.ToTable("document_types");

        builder.Property(type => type.Name).HasMaxLength(DocumentType.MaxName).IsRequired();
        builder.Property(type => type.NormalizedName).HasMaxLength(DocumentType.MaxName).IsRequired();
        builder.Property(type => type.IsActive).IsRequired();

        builder.HasAlternateKey(type => new { type.Id, type.CompanyId });

        builder.HasIndex(type => new { type.CompanyId, type.BranchId, type.NormalizedName })
            .IsUnique()
            .HasDatabaseName("ux_document_types_branch_name")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class RfqTypeConfiguration : IEntityTypeConfiguration<RfqType>
{
    public void Configure(EntityTypeBuilder<RfqType> builder)
    {
        builder.ToTable("rfq_types");

        builder.Property(type => type.Code).HasMaxLength(RfqType.MaxCode).IsRequired();
        builder.Property(type => type.NormalizedCode).HasMaxLength(RfqType.MaxCode).IsRequired();
        builder.Property(type => type.Name).HasMaxLength(RfqType.MaxName).IsRequired();
        builder.Property(type => type.NormalizedName).HasMaxLength(RfqType.MaxName).IsRequired();
        builder.Property(type => type.Description).HasMaxLength(RfqType.MaxDescription);
        builder.Property(type => type.IsActive).IsRequired();

        builder.HasAlternateKey(type => new { type.Id, type.CompanyId });

        builder.HasIndex(type => new { type.CompanyId, type.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_rfq_types_company_code")
            .HasFilter("is_deleted = false");

        builder.HasIndex(type => new { type.CompanyId, type.NormalizedName })
            .IsUnique()
            .HasDatabaseName("ux_rfq_types_company_name")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class ChargeTypeConfiguration : IEntityTypeConfiguration<ChargeType>
{
    public void Configure(EntityTypeBuilder<ChargeType> builder)
    {
        builder.ToTable("charge_types");

        builder.Property(type => type.Code).HasMaxLength(ChargeType.MaxCode).IsRequired();
        builder.Property(type => type.NormalizedCode).HasMaxLength(ChargeType.MaxCode).IsRequired();
        builder.Property(type => type.Name).HasMaxLength(ChargeType.MaxName).IsRequired();
        builder.Property(type => type.NormalizedName).HasMaxLength(ChargeType.MaxName).IsRequired();
        builder.Property(type => type.Description).HasMaxLength(ChargeType.MaxDescription);
        builder.Property(type => type.IsActive).IsRequired();

        builder.HasAlternateKey(type => new { type.Id, type.CompanyId });

        builder.HasIndex(type => new { type.CompanyId, type.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_charge_types_company_code")
            .HasFilter("is_deleted = false");

        builder.HasIndex(type => new { type.CompanyId, type.NormalizedName })
            .IsUnique()
            .HasDatabaseName("ux_charge_types_company_name")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class SupplierCategoryConfiguration : IEntityTypeConfiguration<SupplierCategory>
{
    public void Configure(EntityTypeBuilder<SupplierCategory> builder)
    {
        builder.ToTable("supplier_categories");

        builder.Property(type => type.Code).HasMaxLength(SupplierCategory.MaxCode).IsRequired();
        builder.Property(type => type.NormalizedCode).HasMaxLength(SupplierCategory.MaxCode).IsRequired();
        builder.Property(type => type.Name).HasMaxLength(SupplierCategory.MaxName).IsRequired();
        builder.Property(type => type.NormalizedName).HasMaxLength(SupplierCategory.MaxName).IsRequired();
        builder.Property(type => type.Remarks).HasMaxLength(SupplierCategory.MaxRemarks);
        builder.Property(type => type.IsActive).IsRequired();

        builder.HasAlternateKey(type => new { type.Id, type.CompanyId });

        builder.HasIndex(type => new { type.CompanyId, type.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_supplier_categories_company_code")
            .HasFilter("is_deleted = false");

        builder.HasIndex(type => new { type.CompanyId, type.NormalizedName })
            .IsUnique()
            .HasDatabaseName("ux_supplier_categories_company_name")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class OperationsSettingsConfiguration : IEntityTypeConfiguration<OperationsSettings>
{
    public void Configure(EntityTypeBuilder<OperationsSettings> builder)
    {
        builder.ToTable("operations_settings");

        builder.Property(settings => settings.VendorsLeftOut).HasMaxLength(OperationsSettings.MaxVendorsLeftOut);

        builder.HasIndex(settings => settings.CompanyId)
            .IsUnique()
            .HasDatabaseName("ux_operations_settings_company_id")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class EmirateConfiguration : IEntityTypeConfiguration<Emirate>
{
    public void Configure(EntityTypeBuilder<Emirate> builder)
    {
        builder.ToTable("emirates");

        builder.Property(emirate => emirate.Code).HasMaxLength(Emirate.MaxCode).IsRequired();
        builder.Property(emirate => emirate.Name).HasMaxLength(Emirate.MaxName).IsRequired();

        builder.HasIndex(emirate => emirate.Code)
            .IsUnique()
            .HasDatabaseName("ux_emirates_code")
            .HasFilter("is_deleted = false");
    }
}
