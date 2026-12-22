using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// A supplier's quotation is branch-scoped like the RFQ it is for (docs/adr/0067); its versions, lines, mails and files are company-scoped and name it, and each other, by (id, company), so no row can belong
// to another company's quotation.

internal sealed class SupplierQuotationConfiguration : IEntityTypeConfiguration<SupplierQuotation>
{
    public void Configure(EntityTypeBuilder<SupplierQuotation> builder)
    {
        builder.ToTable("supplier_quotations", table =>
        {
            table.HasCheckConstraint("ck_supplier_quotations_status", "status IN ('New', 'Checked', 'RevisionAsked', 'SupplierToChoose')");
            table.HasCheckConstraint("ck_supplier_quotations_source", "source IN ('Mail', 'Person')");
            table.HasCheckConstraint("ck_supplier_quotations_supplier", "(status = 'SupplierToChoose') = (supplier_id IS NULL)");
            table.HasCheckConstraint("ck_supplier_quotations_latest_revision", "latest_revision BETWEEN 0 AND 99");
        });

        builder.Property(quotation => quotation.Number).HasMaxLength(DocumentNumbers.MaxSupplierQuotationNumberLength).IsRequired();
        builder.Property(quotation => quotation.RfqId).IsRequired();
        builder.Property(quotation => quotation.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(quotation => quotation.Source).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(quotation => quotation.LatestRevision).IsRequired();
        builder.Property(quotation => quotation.ReceivedAt).HasColumnType("timestamp with time zone");
        builder.Property(quotation => quotation.CreatedByName).HasMaxLength(SupplierQuotation.MaxCreatedByName);
        builder.Property(quotation => quotation.CheckedAt).HasColumnType("timestamp with time zone");
        builder.Property(quotation => quotation.CheckedByName).HasMaxLength(SupplierQuotation.MaxCreatedByName);
        builder.Property(quotation => quotation.Changes).IsRequired();

        builder.HasAlternateKey(quotation => new { quotation.Id, quotation.CompanyId });

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(quotation => new { quotation.RfqId, quotation.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(quotation => new { quotation.SupplierId, quotation.CompanyId })
            .HasPrincipalKey(supplier => new { supplier.Id, supplier.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // The number is the company's own, so it is unique in the company whichever branch made it.
        builder.HasIndex(quotation => new { quotation.CompanyId, quotation.Number })
            .IsUnique()
            .HasDatabaseName("ux_supplier_quotations_company_number")
            .HasFilter("is_deleted = false");

        // One quotation of a supplier for an RFQ. Those whose supplier is still to be chosen have none, and any number of them can wait.
        builder.HasIndex(quotation => new { quotation.RfqId, quotation.SupplierId })
            .IsUnique()
            .HasDatabaseName("ux_supplier_quotations_rfq_supplier")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class SupplierQuotationRevisionConfiguration : IEntityTypeConfiguration<SupplierQuotationRevision>
{
    public void Configure(EntityTypeBuilder<SupplierQuotationRevision> builder)
    {
        builder.ToTable("supplier_quotation_revisions", table =>
        {
            table.HasCheckConstraint("ck_supplier_quotation_revisions_number", "number BETWEEN 0 AND 99");
            table.HasCheckConstraint("ck_supplier_quotation_revisions_sending", "sending IN ('Recorded', 'NotSent', 'Sending', 'Sent', 'Failed', 'Undelivered')");
            table.HasCheckConstraint("ck_supplier_quotation_revisions_sent", "(sending IN ('Sent', 'Undelivered')) = (sent_at IS NOT NULL)");
            table.HasCheckConstraint("ck_supplier_quotation_revisions_original", "number > 0 OR sending = 'Recorded'");
            table.HasCheckConstraint("ck_supplier_quotation_revisions_attempts", "attempts >= 0 AND resends >= 0");
            table.HasCheckConstraint("ck_supplier_quotation_revisions_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
            table.HasCheckConstraint("ck_supplier_quotation_revisions_notes_is_array", "jsonb_typeof(notes) = 'array'");
        });

        builder.Property(revision => revision.QuotationId).IsRequired();
        builder.Property(revision => revision.Number).IsRequired();
        builder.Property(revision => revision.Subject).HasMaxLength(SupplierQuotationRevision.MaxSubject);
        builder.Property(revision => revision.Body).HasMaxLength(SupplierQuotationRevision.MaxBody);
        builder.Property(revision => revision.ReplyBy).HasColumnType("date");
        builder.Property(revision => revision.Currency).HasMaxLength(Rfq.CurrencyLength);
        builder.Property(revision => revision.DeliveryTerms).HasMaxLength(SupplierQuotationRevision.MaxDeliveryTerms);
        builder.Property(revision => revision.MadeByName).HasMaxLength(SupplierQuotationRevision.MaxName);
        builder.Property(revision => revision.Sending).HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(revision => revision.SentAt).HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.ReturnedAt).HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.SentByName).HasMaxLength(SupplierQuotationRevision.MaxName);
        builder.Property(revision => revision.LastError).HasMaxLength(SupplierQuotationRevision.MaxError);
        builder.Property(revision => revision.SupplierReference).HasMaxLength(SupplierQuotationRevision.MaxSupplierReference);
        builder.Property(revision => revision.ValidUntil).HasColumnType("date");
        builder.Property(revision => revision.Remarks).HasMaxLength(SupplierQuotationRevision.MaxRemarks);
        builder.Property(revision => revision.AnsweredAt).HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.AnsweredByName).HasMaxLength(SupplierQuotationRevision.MaxName);
        builder.Property(revision => revision.NotesJson).HasColumnName("notes").HasColumnType("jsonb").IsRequired();
        builder.Property(revision => revision.Changes).IsRequired();
        builder.Ignore(revision => revision.RequestId);
        builder.Ignore(revision => revision.CanBeSent);
        builder.Ignore(revision => revision.WasSent);
        builder.Ignore(revision => revision.IsWaiting);

        builder.HasAlternateKey(revision => new { revision.Id, revision.CompanyId });

        // The file its prices were read from is named without a foreign key: that file names this version, and two rows that need each other cannot be saved in one go.
        builder.HasOne<SupplierQuotation>()
            .WithMany()
            .HasForeignKey(revision => new { revision.QuotationId, revision.CompanyId })
            .HasPrincipalKey(quotation => new { quotation.Id, quotation.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(revision => new { revision.QuotationId, revision.Number })
            .IsUnique()
            .HasDatabaseName("ux_supplier_quotation_revisions_quotation_number")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class SupplierQuotationLineConfiguration : IEntityTypeConfiguration<SupplierQuotationLine>
{
    public void Configure(EntityTypeBuilder<SupplierQuotationLine> builder)
    {
        builder.ToTable("supplier_quotation_lines", table =>
        {
            table.HasCheckConstraint("ck_supplier_quotation_lines_number", "number >= 1");
            table.HasCheckConstraint("ck_supplier_quotation_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_supplier_quotation_lines_unit_price", "unit_price IS NULL OR unit_price >= 0");
            table.HasCheckConstraint("ck_supplier_quotation_lines_delivery_days", "delivery_days IS NULL OR delivery_days >= 0");
            table.HasCheckConstraint("ck_supplier_quotation_lines_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
        });

        builder.Property(line => line.RevisionId).IsRequired();
        builder.Property(line => line.Number).IsRequired();
        builder.Property(line => line.ItemCode).HasMaxLength(OrgText.MaxCode);
        builder.Property(line => line.Description).HasMaxLength(SupplierQuotationLine.MaxDescription).IsRequired();
        builder.Property(line => line.Specification).HasMaxLength(SupplierQuotationLine.MaxSpecification);
        builder.Property(line => line.ManufacturerName).HasMaxLength(SupplierQuotationLine.MaxManufacturerName);
        builder.Property(line => line.PartNumber).HasMaxLength(SupplierQuotationLine.MaxPartNumber);
        builder.Property(line => line.Quantity).HasColumnType("numeric(18,3)").IsRequired();
        builder.Property(line => line.UnitCode).HasMaxLength(UnitOfMeasure.MaxCode);
        builder.Property(line => line.RequiredDate).HasColumnType("date");
        builder.Property(line => line.UnitPrice).HasColumnType("numeric(18,4)");
        builder.Property(line => line.Currency).HasMaxLength(Rfq.CurrencyLength);
        builder.Property(line => line.CountryOfOrigin).HasMaxLength(SupplierQuotationLine.MaxCountryOfOrigin);
        builder.Property(line => line.OfferedManufacturer).HasMaxLength(SupplierQuotationLine.MaxManufacturerName);
        builder.Property(line => line.OfferedPartNumber).HasMaxLength(SupplierQuotationLine.MaxPartNumber);
        builder.Property(line => line.Remarks).HasMaxLength(SupplierQuotationLine.MaxRemarks);

        builder.HasOne<SupplierQuotationRevision>()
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

        builder.HasIndex(line => new { line.RevisionId, line.Number })
            .IsUnique()
            .HasDatabaseName("ux_supplier_quotation_lines_revision_number")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class SupplierQuotationMailConfiguration : IEntityTypeConfiguration<SupplierQuotationMail>
{
    public void Configure(EntityTypeBuilder<SupplierQuotationMail> builder)
    {
        builder.ToTable("supplier_quotation_mails", table =>
        {
            table.HasCheckConstraint("ck_supplier_quotation_mails_direction", "direction IN ('Received', 'Sent')");
            table.HasCheckConstraint("ck_supplier_quotation_mails_message_id", "direction = 'Sent' OR message_id IS NOT NULL");
            table.HasCheckConstraint("ck_supplier_quotation_mails_notes_is_array", "jsonb_typeof(notes) = 'array'");
        });

        builder.Property(mail => mail.QuotationId).IsRequired();
        builder.Property(mail => mail.RevisionId).IsRequired();
        builder.Property(mail => mail.Direction).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(mail => mail.MessageId).HasMaxLength(SupplierQuotationMail.MaxMessageId);
        builder.Property(mail => mail.At).HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(mail => mail.SenderName).HasMaxLength(SupplierQuotationMail.MaxSenderName);
        builder.Property(mail => mail.SenderAddress).HasMaxLength(SupplierQuotationMail.MaxSenderAddress);
        builder.Property(mail => mail.Subject).HasMaxLength(SupplierQuotationMail.MaxSubject).IsRequired();
        builder.Property(mail => mail.Text).HasColumnType("text").IsRequired();
        builder.Property(mail => mail.NotesJson).HasColumnName("notes").HasColumnType("jsonb").IsRequired();

        builder.HasAlternateKey(mail => new { mail.Id, mail.CompanyId });

        builder.HasOne<SupplierQuotation>()
            .WithMany()
            .HasForeignKey(mail => new { mail.QuotationId, mail.CompanyId })
            .HasPrincipalKey(quotation => new { quotation.Id, quotation.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierQuotationRevision>()
            .WithMany()
            .HasForeignKey(mail => new { mail.RevisionId, mail.CompanyId })
            .HasPrincipalKey(revision => new { revision.Id, revision.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // One mail is kept once, in the whole organization: it has one mailbox. That is what makes reading the same mail twice harmless.
        builder.HasIndex(mail => mail.MessageId)
            .IsUnique()
            .HasDatabaseName("ux_supplier_quotation_mails_message_id")
            .HasFilter("is_deleted = false AND message_id IS NOT NULL");
    }
}

internal sealed class SupplierQuotationFileConfiguration : IEntityTypeConfiguration<SupplierQuotationFile>
{
    public void Configure(EntityTypeBuilder<SupplierQuotationFile> builder)
    {
        builder.ToTable("supplier_quotation_files", table =>
        {
            table.HasCheckConstraint("ck_supplier_quotation_files_kind", "kind IN ('Mail', 'Person', 'Sheet')");
            table.HasCheckConstraint("ck_supplier_quotation_files_owner", "(quotation_id IS NULL) = (revision_id IS NULL) AND (quotation_id IS NOT NULL OR kind = 'Person')");
            table.HasCheckConstraint("ck_supplier_quotation_files_mail", "(kind = 'Mail') = (mail_id IS NOT NULL)");
            table.HasCheckConstraint("ck_supplier_quotation_files_size", "size_bytes > 0");
            table.HasCheckConstraint("ck_supplier_quotation_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
            table.HasCheckConstraint("ck_supplier_quotation_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
        });

        builder.Property(file => file.Kind).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(file => file.FileName).HasMaxLength(SupplierQuotationFile.MaxFileName).IsRequired();
        builder.Property(file => file.ContentType).HasMaxLength(SupplierQuotationFile.MaxContentType).IsRequired();
        builder.Property(file => file.SizeBytes).IsRequired();
        builder.Property(file => file.Checksum).HasMaxLength(SupplierQuotationFile.ChecksumLength).IsRequired();
        builder.Property(file => file.StorageName).HasMaxLength(SupplierQuotationFile.StorageNameLength).IsRequired();

        builder.HasOne<SupplierQuotation>()
            .WithMany()
            .HasForeignKey(file => new { file.QuotationId, file.CompanyId })
            .HasPrincipalKey(quotation => new { quotation.Id, quotation.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierQuotationRevision>()
            .WithMany()
            .HasForeignKey(file => new { file.RevisionId, file.CompanyId })
            .HasPrincipalKey(revision => new { revision.Id, revision.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierQuotationMail>()
            .WithMany()
            .HasForeignKey(file => new { file.MailId, file.CompanyId })
            .HasPrincipalKey(mail => new { mail.Id, mail.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(file => file.StorageName).IsUnique().HasDatabaseName("ux_supplier_quotation_files_storage_name");
    }
}

// Where the reading of the organization's mailbox stands: it belongs to no company, so nothing filters it, and there is one row.

internal sealed class SupplierReplyInboxConfiguration : IEntityTypeConfiguration<SupplierReplyInbox>
{
    public void Configure(EntityTypeBuilder<SupplierReplyInbox> builder)
    {
        builder.ToTable("supplier_reply_inboxes", table =>
        {
            table.HasCheckConstraint("ck_supplier_reply_inboxes_problem", "(problem_code IS NULL) = (problem_since IS NULL)");
            table.HasCheckConstraint("ck_supplier_reply_inboxes_unfiled", "unfiled_count >= 0");
        });

        builder.Property(inbox => inbox.Key).HasMaxLength(SupplierReplyInbox.MaxKey).IsRequired();
        builder.Property(inbox => inbox.Address).HasMaxLength(SupplierReplyInbox.MaxAddress);
        builder.Property(inbox => inbox.ReadUpTo).HasColumnType("timestamp with time zone");
        builder.Property(inbox => inbox.LastReadAt).HasColumnType("timestamp with time zone");
        builder.Property(inbox => inbox.ProblemCode).HasMaxLength(SupplierReplyInbox.MaxProblemCode);
        builder.Property(inbox => inbox.ProblemMessage).HasMaxLength(SupplierReplyInbox.MaxProblemMessage);
        builder.Property(inbox => inbox.ProblemSince).HasColumnType("timestamp with time zone");
        builder.Property(inbox => inbox.ToldAt).HasColumnType("timestamp with time zone");
        builder.Property(inbox => inbox.LeaseUntil).HasColumnType("timestamp with time zone");
        builder.Property(inbox => inbox.LastUnfiledAt).HasColumnType("timestamp with time zone");
        builder.Property(inbox => inbox.CountedMails).HasColumnType("text[]");

        builder.HasIndex(inbox => inbox.Key).IsUnique().HasDatabaseName("ux_supplier_reply_inboxes_key").HasFilter("is_deleted = false");
    }
}
