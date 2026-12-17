using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// A supplier is branch-scoped, so its company_id and branch_id come from the platform. What belongs to it (bank accounts, contacts, terms,
// documents, files) is company-scoped and refers to it by (supplier_id, company_id), so no row can belong to another company's supplier.

internal static class SupplierRules
{
    /// <summary>An emirate is only ever kept beside the country that has them.</summary>
    public const string EmirateOnlyInTheEmirates = "emirate_code IS NULL OR country_code IS NOT DISTINCT FROM 'AE'";
}

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers", table =>
        {
            table.HasCheckConstraint("ck_suppliers_inactive_reason", "is_active OR inactive_reason IS NOT NULL");
            table.HasCheckConstraint("ck_suppliers_emirate", SupplierRules.EmirateOnlyInTheEmirates);
        });

        builder.Property(supplier => supplier.Code).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(supplier => supplier.NormalizedCode).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(supplier => supplier.Name).HasMaxLength(Supplier.MaxName).IsRequired();
        builder.Property(supplier => supplier.NormalizedName).HasMaxLength(Supplier.MaxName).IsRequired();
        builder.Property(supplier => supplier.IsActive).IsRequired();
        builder.Property(supplier => supplier.InactiveReason).HasMaxLength(Supplier.MaxReason);
        builder.Property(supplier => supplier.ActiveFrom).HasColumnType("date").IsRequired();
        builder.Property(supplier => supplier.TaxNumber).HasMaxLength(Supplier.MaxTaxNumber);
        builder.Property(supplier => supplier.TradeLicenceNumber).HasMaxLength(Supplier.MaxTradeLicenceNumber);
        builder.Property(supplier => supplier.CountryCode).HasMaxLength(OrgText.CountryCodeLength);
        builder.Property(supplier => supplier.EmirateCode).HasMaxLength(Emirate.MaxCode);
        builder.Property(supplier => supplier.Location).HasMaxLength(Supplier.MaxLocation);
        builder.Property(supplier => supplier.PoBox).HasMaxLength(Supplier.MaxPoBox);
        builder.Property(supplier => supplier.Mobile).HasMaxLength(Supplier.MaxPhone);
        builder.Property(supplier => supplier.Phone).HasMaxLength(Supplier.MaxPhone);
        builder.Property(supplier => supplier.Email).HasMaxLength(Supplier.MaxEmail);
        builder.Property(supplier => supplier.Website).HasMaxLength(Supplier.MaxWebsite);
        builder.Property(supplier => supplier.Fax).HasMaxLength(Supplier.MaxPhone);
        builder.Property(supplier => supplier.Address).HasMaxLength(Supplier.MaxAddress);
        builder.Property(supplier => supplier.Revision).IsRequired();

        builder.HasAlternateKey(supplier => new { supplier.Id, supplier.CompanyId });

        builder.HasOne<PaymentSchedule>()
            .WithMany()
            .HasForeignKey(supplier => new { supplier.PaymentScheduleId, supplier.CompanyId })
            .HasPrincipalKey(schedule => new { schedule.Id, schedule.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierCategory>()
            .WithMany()
            .HasForeignKey(supplier => new { supplier.SupplierCategoryId, supplier.CompanyId })
            .HasPrincipalKey(category => new { category.Id, category.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // The supplier ID is unique within the company, whichever branch added the supplier, so switching the branch-wise choice can never
        // show two suppliers with one ID.
        builder.HasIndex(supplier => new { supplier.CompanyId, supplier.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_suppliers_company_id_normalized_code")
            .HasFilter("is_deleted = false");

        // What a manufacturer is found by when a customer's RFQ says its name (docs/adr/0063); not unique, since manufacturers of one name are told apart by their IDs.
        builder.HasIndex(supplier => new { supplier.CompanyId, supplier.NormalizedName }).HasDatabaseName("ix_suppliers_company_name_lookup");
    }
}

internal sealed class SupplierBankAccountConfiguration : IEntityTypeConfiguration<SupplierBankAccount>
{
    public void Configure(EntityTypeBuilder<SupplierBankAccount> builder)
    {
        builder.ToTable("supplier_bank_accounts", table =>
        {
            table.HasCheckConstraint("ck_supplier_bank_accounts_number", "account_number IS NOT NULL OR iban IS NOT NULL");
            table.HasCheckConstraint("ck_supplier_bank_accounts_emirate", SupplierRules.EmirateOnlyInTheEmirates);
        });

        builder.Property(account => account.SupplierId).IsRequired();
        builder.Property(account => account.AccountName).HasMaxLength(SupplierBankAccount.MaxAccountName).IsRequired();
        builder.Property(account => account.AccountNumber).HasMaxLength(SupplierBankAccount.MaxAccountNumber);
        builder.Property(account => account.Iban).HasMaxLength(IbanFormat.MaxLength);
        builder.Property(account => account.BankName).HasMaxLength(SupplierBankAccount.MaxBankName).IsRequired();
        builder.Property(account => account.BankBranch).HasMaxLength(SupplierBankAccount.MaxBankBranch);
        builder.Property(account => account.SwiftCode).HasMaxLength(SwiftFormat.MaxLength);
        builder.Property(account => account.CurrencyCode).HasMaxLength(SupplierBankAccount.CurrencyCodeLength);
        builder.Property(account => account.CountryCode).HasMaxLength(OrgText.CountryCodeLength);
        builder.Property(account => account.EmirateCode).HasMaxLength(Emirate.MaxCode);
        builder.Property(account => account.BankAddress).HasMaxLength(SupplierBankAccount.MaxBankAddress);
        builder.Property(account => account.IsDefault).IsRequired();
        builder.Property(account => account.SortOrder).IsRequired();

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(account => new { account.SupplierId, account.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SupplierContactConfiguration : IEntityTypeConfiguration<SupplierContact>
{
    public void Configure(EntityTypeBuilder<SupplierContact> builder)
    {
        builder.ToTable("supplier_contacts");

        builder.Property(contact => contact.SupplierId).IsRequired();
        builder.Property(contact => contact.Name).HasMaxLength(SupplierContact.MaxName).IsRequired();
        builder.Property(contact => contact.Number).HasMaxLength(SupplierContact.MaxNumber);
        builder.Property(contact => contact.Designation).HasMaxLength(SupplierContact.MaxDesignation);
        builder.Property(contact => contact.Email).HasMaxLength(SupplierContact.MaxEmail);
        builder.Property(contact => contact.SortOrder).IsRequired();

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(contact => new { contact.SupplierId, contact.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SupplierTermConfiguration : IEntityTypeConfiguration<SupplierTerm>
{
    public void Configure(EntityTypeBuilder<SupplierTerm> builder)
    {
        builder.ToTable("supplier_terms");

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(term => new { term.SupplierId, term.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TermsAndConditions>()
            .WithMany()
            .HasForeignKey(term => new { term.TermsId, term.CompanyId })
            .HasPrincipalKey(terms => new { terms.Id, terms.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(term => new { term.SupplierId, term.TermsId })
            .IsUnique()
            .HasDatabaseName("ux_supplier_terms_supplier_id_terms_id")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class SupplierFileConfiguration : IEntityTypeConfiguration<SupplierFile>
{
    public void Configure(EntityTypeBuilder<SupplierFile> builder)
    {
        builder.ToTable("supplier_files", table =>
        {
            table.HasCheckConstraint("ck_supplier_files_purpose", "purpose IN ('picture', 'document')");
            table.HasCheckConstraint("ck_supplier_files_size", "size_bytes > 0");
            table.HasCheckConstraint("ck_supplier_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
            table.HasCheckConstraint("ck_supplier_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
        });

        builder.Property(file => file.Purpose).HasMaxLength(SupplierFile.MaxPurpose).IsRequired();
        builder.Property(file => file.FileName).HasMaxLength(SupplierFile.MaxFileName).IsRequired();
        builder.Property(file => file.ContentType).HasMaxLength(SupplierFile.MaxContentType).IsRequired();
        builder.Property(file => file.SizeBytes).IsRequired();
        builder.Property(file => file.Checksum).HasMaxLength(SupplierFile.ChecksumLength).IsRequired();
        builder.Property(file => file.StorageName).HasMaxLength(SupplierFile.StorageNameLength).IsRequired();

        builder.HasAlternateKey(file => new { file.Id, file.CompanyId });

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(file => new { file.SupplierId, file.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(file => file.StorageName).IsUnique().HasDatabaseName("ux_supplier_files_storage_name");
    }
}

internal sealed class SupplierDocumentConfiguration : IEntityTypeConfiguration<SupplierDocument>
{
    public void Configure(EntityTypeBuilder<SupplierDocument> builder)
    {
        builder.ToTable("supplier_documents");

        builder.Property(document => document.ExpiryDate).HasColumnType("date");
        builder.Property(document => document.Remarks).HasMaxLength(SupplierDocument.MaxRemarks);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(document => new { document.SupplierId, document.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<DocumentType>()
            .WithMany()
            .HasForeignKey(document => new { document.DocumentTypeId, document.CompanyId })
            .HasPrincipalKey(type => new { type.Id, type.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierFile>()
            .WithMany()
            .HasForeignKey(document => new { document.FileId, document.CompanyId })
            .HasPrincipalKey(file => new { file.Id, file.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
