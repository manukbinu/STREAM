using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// A customer is branch-scoped, so its company_id and branch_id come from the platform. What belongs to it (contacts, terms, documents,
// files) is company-scoped and refers to it by (customer_id, company_id), so no row can belong to another company's customer.

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers", table => table.HasCheckConstraint("ck_customers_inactive_reason", "is_active OR inactive_reason IS NOT NULL"));

        builder.Property(customer => customer.Code).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(customer => customer.NormalizedCode).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(customer => customer.Name).HasMaxLength(Customer.MaxName).IsRequired();
        builder.Property(customer => customer.IsActive).IsRequired();
        builder.Property(customer => customer.InactiveReason).HasMaxLength(Customer.MaxReason);
        builder.Property(customer => customer.TaxNumber).HasMaxLength(Customer.MaxTaxNumber);
        builder.Property(customer => customer.CountryCode).HasMaxLength(OrgText.CountryCodeLength);
        builder.Property(customer => customer.EmirateCode).HasMaxLength(Emirate.MaxCode);
        builder.Property(customer => customer.AccountNumber).HasMaxLength(Customer.MaxAccountNumber);
        builder.Property(customer => customer.Phone).HasMaxLength(Customer.MaxPhone);
        builder.Property(customer => customer.Mobile).HasMaxLength(Customer.MaxPhone);
        builder.Property(customer => customer.Fax).HasMaxLength(Customer.MaxPhone);
        builder.Property(customer => customer.Email).HasMaxLength(Customer.MaxEmail);
        builder.Property(customer => customer.Website).HasMaxLength(Customer.MaxWebsite);
        builder.Property(customer => customer.PoBox).HasMaxLength(Customer.MaxPoBox);
        builder.Property(customer => customer.Address).HasMaxLength(Customer.MaxAddress);
        builder.Property(customer => customer.Revision).IsRequired();

        builder.HasAlternateKey(customer => new { customer.Id, customer.CompanyId });

        builder.HasOne<PaymentSchedule>()
            .WithMany()
            .HasForeignKey(customer => new { customer.PaymentScheduleId, customer.CompanyId })
            .HasPrincipalKey(schedule => new { schedule.Id, schedule.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // The customer ID is unique within the company, whichever branch added the customer, so switching the branch-wise choice can never
        // show two customers with one ID.
        builder.HasIndex(customer => new { customer.CompanyId, customer.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_customers_company_id_normalized_code")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class CustomerContactConfiguration : IEntityTypeConfiguration<CustomerContact>
{
    public void Configure(EntityTypeBuilder<CustomerContact> builder)
    {
        builder.ToTable("customer_contacts");

        builder.Property(contact => contact.CustomerId).IsRequired();
        builder.Property(contact => contact.Name).HasMaxLength(CustomerContact.MaxName).IsRequired();
        builder.Property(contact => contact.Number).HasMaxLength(CustomerContact.MaxNumber);
        builder.Property(contact => contact.Designation).HasMaxLength(CustomerContact.MaxDesignation);
        builder.Property(contact => contact.Email).HasMaxLength(CustomerContact.MaxEmail);
        builder.Property(contact => contact.SortOrder).IsRequired();

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(contact => new { contact.CustomerId, contact.CompanyId })
            .HasPrincipalKey(customer => new { customer.Id, customer.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CustomerTermConfiguration : IEntityTypeConfiguration<CustomerTerm>
{
    public void Configure(EntityTypeBuilder<CustomerTerm> builder)
    {
        builder.ToTable("customer_terms");

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(term => new { term.CustomerId, term.CompanyId })
            .HasPrincipalKey(customer => new { customer.Id, customer.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TermsAndConditions>()
            .WithMany()
            .HasForeignKey(term => new { term.TermsId, term.CompanyId })
            .HasPrincipalKey(terms => new { terms.Id, terms.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(term => new { term.CustomerId, term.TermsId })
            .IsUnique()
            .HasDatabaseName("ux_customer_terms_customer_id_terms_id")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class CustomerFileConfiguration : IEntityTypeConfiguration<CustomerFile>
{
    public void Configure(EntityTypeBuilder<CustomerFile> builder)
    {
        builder.ToTable("customer_files", table =>
        {
            table.HasCheckConstraint("ck_customer_files_purpose", "purpose IN ('picture', 'document')");
            table.HasCheckConstraint("ck_customer_files_size", "size_bytes > 0");
            table.HasCheckConstraint("ck_customer_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
            table.HasCheckConstraint("ck_customer_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
        });

        builder.Property(file => file.Purpose).HasMaxLength(CustomerFile.MaxPurpose).IsRequired();
        builder.Property(file => file.FileName).HasMaxLength(CustomerFile.MaxFileName).IsRequired();
        builder.Property(file => file.ContentType).HasMaxLength(CustomerFile.MaxContentType).IsRequired();
        builder.Property(file => file.SizeBytes).IsRequired();
        builder.Property(file => file.Checksum).HasMaxLength(CustomerFile.ChecksumLength).IsRequired();
        builder.Property(file => file.StorageName).HasMaxLength(CustomerFile.StorageNameLength).IsRequired();

        builder.HasAlternateKey(file => new { file.Id, file.CompanyId });

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(file => new { file.CustomerId, file.CompanyId })
            .HasPrincipalKey(customer => new { customer.Id, customer.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(file => file.StorageName).IsUnique().HasDatabaseName("ux_customer_files_storage_name");
    }
}

internal sealed class CustomerDocumentConfiguration : IEntityTypeConfiguration<CustomerDocument>
{
    public void Configure(EntityTypeBuilder<CustomerDocument> builder)
    {
        builder.ToTable("customer_documents");

        builder.Property(document => document.ExpiryDate).HasColumnType("date");
        builder.Property(document => document.Remarks).HasMaxLength(CustomerDocument.MaxRemarks);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(document => new { document.CustomerId, document.CompanyId })
            .HasPrincipalKey(customer => new { customer.Id, customer.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<DocumentType>()
            .WithMany()
            .HasForeignKey(document => new { document.DocumentTypeId, document.CompanyId })
            .HasPrincipalKey(type => new { type.Id, type.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CustomerFile>()
            .WithMany()
            .HasForeignKey(document => new { document.FileId, document.CompanyId })
            .HasPrincipalKey(file => new { file.Id, file.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
