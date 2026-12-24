using CompanyERP.Administration.Domain.Notifications;
using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// An RFQ is branch-scoped, so its company_id and branch_id come from the platform; it has no financial period. Its lines and files are company-scoped and refer to it by
// (rfq_id, company_id), so no row can belong to another company's RFQ. The customer, the items and the units are named the same way, so an RFQ can never refer to another company's.

internal sealed class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.ToTable("document_sequences", table =>
        {
            table.HasCheckConstraint("ck_document_sequences_last_number", "last_number >= 0");
            table.HasCheckConstraint("ck_document_sequences_year", "year BETWEEN 2000 AND 9999");
        });

        builder.Property(sequence => sequence.Kind).HasMaxLength(DocumentKinds.MaxKind).IsRequired();
        builder.Property(sequence => sequence.Year).IsRequired();
        builder.Property(sequence => sequence.LastNumber).IsRequired();

        // One running number for a kind of document in a company and a year.
        builder.HasIndex(sequence => new { sequence.CompanyId, sequence.Kind, sequence.Year })
            .IsUnique()
            .HasDatabaseName("ux_document_sequences_company_kind_year")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class RfqConfiguration : IEntityTypeConfiguration<Rfq>
{
    public void Configure(EntityTypeBuilder<Rfq> builder)
    {
        builder.ToTable("rfqs", table =>
        {
            table.HasCheckConstraint("ck_rfqs_status", "status IN ('Draft', 'Submitted', 'Returned', 'Approved', 'Sent')");
            table.HasCheckConstraint("ck_rfqs_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
        });

        builder.Property(rfq => rfq.Number).HasMaxLength(DocumentNumbers.MaxRfqNumberLength).IsRequired();
        builder.Property(rfq => rfq.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(rfq => rfq.CustomerId).IsRequired();
        builder.Property(rfq => rfq.CustomerRfqNumber).HasMaxLength(Rfq.MaxCustomerRfqNumber);
        builder.Property(rfq => rfq.RfqDate).HasColumnType("date");
        builder.Property(rfq => rfq.Title).HasMaxLength(Rfq.MaxTitle);
        builder.Property(rfq => rfq.BuyerName).HasMaxLength(Rfq.MaxBuyerName);
        builder.Property(rfq => rfq.BuyerEmail).HasMaxLength(Rfq.MaxBuyerEmail);
        builder.Property(rfq => rfq.Currency).HasMaxLength(Rfq.CurrencyLength);
        builder.Property(rfq => rfq.Incoterm).HasMaxLength(Rfq.MaxIncoterm);
        builder.Property(rfq => rfq.IncotermPlace).HasMaxLength(Rfq.MaxIncotermPlace);
        builder.Property(rfq => rfq.ShipTo).HasMaxLength(Rfq.MaxShipTo);
        builder.Property(rfq => rfq.Remarks).HasMaxLength(Rfq.MaxRemarks);
        builder.Property(rfq => rfq.CreatedByName).HasMaxLength(Rfq.MaxCreatedByName).IsRequired();
        builder.Property(rfq => rfq.Revision).IsRequired();
        builder.Property(rfq => rfq.ApproverRoleName).HasMaxLength(RfqSettings.MaxRoleName);
        builder.Property(rfq => rfq.ReturnReason).HasMaxLength(Rfq.MaxReturnReason);
        builder.Property(rfq => rfq.StatusChangedAt).HasColumnType("timestamp with time zone");
        builder.Property(rfq => rfq.StatusChangedByName).HasMaxLength(Rfq.MaxCreatedByName);
        builder.Property(rfq => rfq.EnquirySubject).HasMaxLength(Rfq.MaxEnquirySubject);
        builder.Property(rfq => rfq.EnquiryBody).HasMaxLength(Rfq.MaxEnquiryBody);
        builder.Property(rfq => rfq.ReplyBy).HasColumnType("date");

        builder.HasAlternateKey(rfq => new { rfq.Id, rfq.CompanyId });

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(rfq => new { rfq.CustomerId, rfq.CompanyId })
            .HasPrincipalKey(customer => new { customer.Id, customer.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RfqType>()
            .WithMany()
            .HasForeignKey(rfq => new { rfq.RfqTypeId, rfq.CompanyId })
            .HasPrincipalKey(type => new { type.Id, type.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // The number is the company's own, so it is unique in the company whichever branch made the RFQ.
        builder.HasIndex(rfq => new { rfq.CompanyId, rfq.Number })
            .IsUnique()
            .HasDatabaseName("ux_rfqs_company_number")
            .HasFilter("is_deleted = false");

        builder.HasIndex(rfq => new { rfq.CompanyId, rfq.CustomerId }).HasDatabaseName("ix_rfqs_company_customer");
    }
}

internal sealed class RfqLineConfiguration : IEntityTypeConfiguration<RfqLine>
{
    public void Configure(EntityTypeBuilder<RfqLine> builder)
    {
        builder.ToTable("rfq_lines", table =>
        {
            table.HasCheckConstraint("ck_rfq_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_rfq_lines_details_is_array", "jsonb_typeof(details) = 'array'");
        });

        builder.Property(line => line.RfqId).IsRequired();
        builder.Property(line => line.SortOrder).IsRequired();
        builder.Property(line => line.CustomerLineReference).HasMaxLength(RfqLine.MaxCustomerLineReference);
        builder.Property(line => line.CustomerMaterialNumber).HasMaxLength(RfqLine.MaxMaterialNumber);
        builder.Property(line => line.Description).HasMaxLength(RfqLine.MaxDescription).IsRequired();
        builder.Property(line => line.Quantity).HasColumnType("numeric(18,3)").IsRequired();
        builder.Property(line => line.RequiredDate).HasColumnType("date");
        builder.Property(line => line.Specification).HasMaxLength(RfqLine.MaxSpecification);
        builder.Property(line => line.ManufacturerName).HasMaxLength(RfqLine.MaxManufacturerName);
        builder.Property(line => line.PartNumber).HasMaxLength(RfqLine.MaxPartNumber);
        builder.Property(line => line.DetailsJson).HasColumnName("details").HasColumnType("jsonb").IsRequired();

        // The enquiries of a supplier name the lines they ask about by (id, company), so no enquiry can name another company's line.
        builder.HasAlternateKey(line => new { line.Id, line.CompanyId });

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(line => new { line.RfqId, line.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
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

        builder.HasIndex(line => new { line.RfqId, line.SortOrder }).HasDatabaseName("ix_rfq_lines_rfq_sort_order");
        builder.HasIndex(line => new { line.CompanyId, line.ItemId }).HasDatabaseName("ix_rfq_lines_company_item");
    }
}

internal sealed class RfqFileConfiguration : IEntityTypeConfiguration<RfqFile>
{
    public void Configure(EntityTypeBuilder<RfqFile> builder)
    {
        builder.ToTable("rfq_files", table =>
        {
            table.HasCheckConstraint("ck_rfq_files_size", "size_bytes > 0");
            table.HasCheckConstraint("ck_rfq_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
            table.HasCheckConstraint("ck_rfq_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
        });

        builder.Property(file => file.FileName).HasMaxLength(RfqFile.MaxFileName).IsRequired();
        builder.Property(file => file.ContentType).HasMaxLength(RfqFile.MaxContentType).IsRequired();
        builder.Property(file => file.SizeBytes).IsRequired();
        builder.Property(file => file.Checksum).HasMaxLength(RfqFile.ChecksumLength).IsRequired();
        builder.Property(file => file.StorageName).HasMaxLength(RfqFile.StorageNameLength).IsRequired();

        builder.HasAlternateKey(file => new { file.Id, file.CompanyId });

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(file => new { file.RfqId, file.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(file => file.StorageName).IsUnique().HasDatabaseName("ux_rfq_files_storage_name");
    }
}

internal sealed class RfqImportConfiguration : IEntityTypeConfiguration<RfqImport>
{
    public void Configure(EntityTypeBuilder<RfqImport> builder)
    {
        builder.ToTable("rfq_imports", table =>
        {
            table.HasCheckConstraint("ck_rfq_imports_status", "status IN ('Reading', 'Ready', 'Unreadable', 'Failed', 'Read')");
            table.HasCheckConstraint("ck_rfq_imports_file_ids_is_array", "jsonb_typeof(file_ids) = 'array'");
            table.HasCheckConstraint("ck_rfq_imports_warnings_is_array", "jsonb_typeof(warnings) = 'array'");
        });

        builder.Property(import => import.CustomerId).IsRequired();
        builder.Property(import => import.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(import => import.Reader).HasMaxLength(RfqImport.MaxReader);
        builder.Property(import => import.FileIdsJson).HasColumnName("file_ids").HasColumnType("jsonb").IsRequired();
        builder.Property(import => import.WarningsJson).HasColumnName("warnings").HasColumnType("jsonb").IsRequired();
        builder.Property(import => import.NeedsCheck).IsRequired();
        builder.Property(import => import.CheckedAt).HasColumnType("timestamp with time zone");
        builder.Property(import => import.CheckedByName).HasMaxLength(RfqImport.MaxCheckedByName);
        builder.Property(import => import.ErrorCode).HasMaxLength(RfqImport.MaxErrorCode);
        builder.Property(import => import.ErrorMessage).HasMaxLength(RfqImport.MaxErrorMessage);
        builder.Property(import => import.ReadingJson).HasColumnName("reading").HasColumnType("jsonb");
        builder.Property(import => import.LeaseUntil).HasColumnType("timestamp with time zone");
        builder.Property(import => import.ReadAttempts).IsRequired().HasDefaultValue(0);
        builder.Property(import => import.AiModel).HasMaxLength(RfqImport.MaxAiModel);

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(import => new { import.RfqId, import.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(import => new { import.CustomerId, import.CompanyId })
            .HasPrincipalKey(customer => new { customer.Id, customer.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(import => new { import.CompanyId, import.RfqId }).HasDatabaseName("ix_rfq_imports_company_rfq");
    }
}

internal sealed class RfqSettingsConfiguration : IEntityTypeConfiguration<RfqSettings>
{
    public void Configure(EntityTypeBuilder<RfqSettings> builder)
    {
        builder.ToTable("rfq_settings", table =>
        {
            table.HasCheckConstraint("ck_rfq_settings_quotation_roles_is_array", "jsonb_typeof(quotation_roles) = 'array'");
            table.HasCheckConstraint("ck_rfq_settings_proposal_vat_percent", "proposal_vat_percent IS NULL OR proposal_vat_percent BETWEEN 0 AND 100");
        });

        // The roles are Identity's: only their ids and the names they had are kept, never a foreign key into another service's tables.
        builder.Property(settings => settings.ApproverRoleName).HasMaxLength(RfqSettings.MaxRoleName);
        builder.Property(settings => settings.CostSheetApproverRoleName).HasMaxLength(RfqSettings.MaxRoleName);
        builder.Property(settings => settings.QuotationRolesJson).HasColumnName("quotation_roles").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb");
        builder.Property(settings => settings.EnquirySubject).HasMaxLength(Rfq.MaxEnquirySubject);
        builder.Property(settings => settings.EnquiryBody).HasMaxLength(Rfq.MaxEnquiryBody);
        builder.Property(settings => settings.ProposalVatPercent).HasColumnType("numeric(6,3)");
        builder.Property(settings => settings.ProposalSubject).HasMaxLength(ProposalRevision.MaxSubject);
        builder.Property(settings => settings.ProposalBody).HasMaxLength(ProposalRevision.MaxBody);

        builder.HasIndex(settings => settings.CompanyId)
            .IsUnique()
            .HasDatabaseName("ux_rfq_settings_company_id")
            .HasFilter("is_deleted = false");
    }
}

// A notification is not a company's data: a person reads theirs across the companies they work in. It names the company and the branch it is about in columns of its own, which no query filter reads.

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", table =>
        {
            table.HasCheckConstraint("ck_notifications_one_addressee", "(user_id IS NULL) <> (role_ids IS NULL)");
            table.HasCheckConstraint("ck_notifications_role_ids", "role_ids IS NULL OR cardinality(role_ids) > 0");
        });

        builder.Property(notification => notification.TargetCompanyId).IsRequired();
        builder.Property(notification => notification.Kind).HasMaxLength(Notification.MaxKind).IsRequired();
        builder.Property(notification => notification.Title).HasMaxLength(Notification.MaxTitle).IsRequired();
        builder.Property(notification => notification.Body).HasMaxLength(Notification.MaxBody);
        builder.Property(notification => notification.Link).HasMaxLength(Notification.MaxLink);
        builder.Property(notification => notification.RecordType).HasMaxLength(Notification.MaxRecordType);
        builder.Property(notification => notification.ResolvedAt).HasColumnType("timestamp with time zone");
        builder.Property(notification => notification.RoleIds).HasColumnType("bigint[]");

        // What is read for a person: what is addressed to them, or to a role they hold, in a company they work in, that is not answered. The roles are a list, searched for any of the person's own.
        builder.HasIndex(notification => new { notification.UserId, notification.TargetCompanyId }).HasDatabaseName("ix_notifications_user_company");
        builder.HasIndex(notification => notification.RoleIds).HasMethod("gin").HasDatabaseName("ix_notifications_role_ids");
        builder.HasIndex(notification => new { notification.RecordType, notification.RecordId }).HasDatabaseName("ix_notifications_record");
    }
}

internal sealed class NotificationReadConfiguration : IEntityTypeConfiguration<NotificationRead>
{
    public void Configure(EntityTypeBuilder<NotificationRead> builder)
    {
        builder.ToTable("notification_reads");

        builder.Property(read => read.ReadAt).HasColumnType("timestamp with time zone");

        builder.HasOne<Notification>()
            .WithMany()
            .HasForeignKey(read => read.NotificationId)
            .OnDelete(DeleteBehavior.Restrict);

        // One person reads a notification once.
        builder.HasIndex(read => new { read.NotificationId, read.UserId })
            .IsUnique()
            .HasDatabaseName("ux_notification_reads_notification_user")
            .HasFilter("is_deleted = false");
        builder.HasIndex(read => read.UserId).HasDatabaseName("ix_notification_reads_user");
    }
}

internal sealed class RfqEnquiryConfiguration : IEntityTypeConfiguration<RfqEnquiry>
{
    public void Configure(EntityTypeBuilder<RfqEnquiry> builder)
    {
        builder.ToTable("rfq_enquiries", table =>
        {
            table.HasCheckConstraint("ck_rfq_enquiries_status", "status IN ('NotSent', 'Sending', 'Sent', 'Failed')");
            table.HasCheckConstraint("ck_rfq_enquiries_sent", "(status = 'Sent') = (sent_at IS NOT NULL)");
            table.HasCheckConstraint("ck_rfq_enquiries_attempts", "attempts >= 0 AND resends >= 0");
            table.HasCheckConstraint("ck_rfq_enquiries_delivery_failed", "delivery_failed_at IS NULL OR status = 'Sent'");
        });

        builder.Property(enquiry => enquiry.RfqId).IsRequired();
        builder.Property(enquiry => enquiry.SupplierId).IsRequired();
        builder.Property(enquiry => enquiry.Subject).HasMaxLength(RfqEnquiry.MaxSubject);
        builder.Property(enquiry => enquiry.Body).HasMaxLength(RfqEnquiry.MaxBody);
        builder.Property(enquiry => enquiry.Status).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(enquiry => enquiry.SentAt).HasColumnType("timestamp with time zone");
        builder.Property(enquiry => enquiry.SentByName).HasMaxLength(Rfq.MaxCreatedByName);
        builder.Property(enquiry => enquiry.LastError).HasMaxLength(RfqEnquiry.MaxError);
        builder.Property(enquiry => enquiry.DeliveryFailedAt).HasColumnType("timestamp with time zone");
        builder.Property(enquiry => enquiry.ReturnedAt).HasColumnType("timestamp with time zone");
        builder.Property(enquiry => enquiry.Resends).IsRequired().HasDefaultValue(0);
        builder.Ignore(enquiry => enquiry.IsLocked);
        builder.Ignore(enquiry => enquiry.IsDone);
        builder.Ignore(enquiry => enquiry.RequestId);

        builder.HasAlternateKey(enquiry => new { enquiry.Id, enquiry.CompanyId });

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(enquiry => new { enquiry.RfqId, enquiry.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(enquiry => new { enquiry.SupplierId, enquiry.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // An RFQ is asked of a supplier once.
        builder.HasIndex(enquiry => new { enquiry.RfqId, enquiry.SupplierId })
            .IsUnique()
            .HasDatabaseName("ux_rfq_enquiries_rfq_supplier")
            .HasFilter("is_deleted = false");

        builder.HasIndex(enquiry => enquiry.SupplierId).HasDatabaseName("ix_rfq_enquiries_supplier");
    }
}

internal sealed class RfqEnquiryLineConfiguration : IEntityTypeConfiguration<RfqEnquiryLine>
{
    public void Configure(EntityTypeBuilder<RfqEnquiryLine> builder)
    {
        builder.ToTable("rfq_enquiry_lines");

        builder.Property(line => line.EnquiryId).IsRequired();
        builder.Property(line => line.RfqLineId).IsRequired();

        builder.HasOne<RfqEnquiry>()
            .WithMany()
            .HasForeignKey(line => new { line.EnquiryId, line.CompanyId })
            .HasPrincipalKey(enquiry => new { enquiry.Id, enquiry.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RfqLine>()
            .WithMany()
            .HasForeignKey(line => new { line.RfqLineId, line.CompanyId })
            .HasPrincipalKey(rfqLine => new { rfqLine.Id, rfqLine.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(line => new { line.EnquiryId, line.RfqLineId })
            .IsUnique()
            .HasDatabaseName("ux_rfq_enquiry_lines_enquiry_line")
            .HasFilter("is_deleted = false");

        builder.HasIndex(line => line.RfqLineId).HasDatabaseName("ix_rfq_enquiry_lines_rfq_line");
    }
}

internal sealed class RfqEnquiryFileConfiguration : IEntityTypeConfiguration<RfqEnquiryFile>
{
    public void Configure(EntityTypeBuilder<RfqEnquiryFile> builder)
    {
        builder.ToTable("rfq_enquiry_files", table =>
        {
            table.HasCheckConstraint("ck_rfq_enquiry_files_size", "size_bytes > 0");
            table.HasCheckConstraint("ck_rfq_enquiry_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
            table.HasCheckConstraint("ck_rfq_enquiry_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
        });

        builder.Property(file => file.EnquiryId).IsRequired();
        builder.Property(file => file.FileName).HasMaxLength(RfqEnquiryFile.MaxFileName).IsRequired();
        builder.Property(file => file.ContentType).HasMaxLength(RfqEnquiryFile.MaxContentType).IsRequired();
        builder.Property(file => file.SizeBytes).IsRequired();
        builder.Property(file => file.Checksum).HasColumnType("character(64)").IsRequired();
        builder.Property(file => file.StorageName).HasColumnType("character(32)").IsRequired();

        builder.HasOne<RfqEnquiry>()
            .WithMany()
            .HasForeignKey(file => new { file.EnquiryId, file.CompanyId })
            .HasPrincipalKey(enquiry => new { enquiry.Id, enquiry.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(file => file.EnquiryId).HasDatabaseName("ix_rfq_enquiry_files_enquiry");
    }
}
