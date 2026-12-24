using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Organization;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// A proposal is branch-scoped like the RFQ and the cost sheet it is made from (docs/adr/0071); its versions, items, terms, mails and files are company-scoped and name it, and each other, by (id, company), so no
// row can belong to another company's proposal. The database checks what a customer was told: every sum adds up, and what was sent is there as a whole.

internal sealed class ProposalConfiguration : IEntityTypeConfiguration<Proposal>
{
    public void Configure(EntityTypeBuilder<Proposal> builder)
    {
        builder.ToTable("proposals", table =>
        {
            table.HasCheckConstraint("ck_proposals_status", "status IN ('Draft', 'Sent', 'Finalised', 'NotAccepted')");
            table.HasCheckConstraint("ck_proposals_latest_revision", "latest_revision BETWEEN 0 AND 99");

            // A revision is only made of what was sent, and only what was sent ends.
            table.HasCheckConstraint("ck_proposals_sent", "sent_at IS NOT NULL OR (status = 'Draft' AND latest_revision = 0)");
            table.HasCheckConstraint("ck_proposals_not_accepted_reason", "(status = 'NotAccepted') = (not_accepted_reason IS NOT NULL)");
            table.HasCheckConstraint("ck_proposals_customer_order", "status = 'Finalised' OR (customer_order_number IS NULL AND customer_order_date IS NULL)");
            table.HasCheckConstraint("ck_proposals_decided", "num_nonnulls(decided_at, decided_by, decided_by_name) IN (0, 3) AND (status IN ('Draft', 'Sent') OR decided_at IS NOT NULL)");
        });

        builder.Property(proposal => proposal.Number).HasMaxLength(DocumentNumbers.MaxProposalNumberLength).IsRequired();
        builder.Property(proposal => proposal.RfqId).IsRequired();
        builder.Property(proposal => proposal.CostSheetId).IsRequired();
        builder.Property(proposal => proposal.Status).HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(proposal => proposal.LatestRevision).IsRequired();
        builder.Property(proposal => proposal.SentAt).HasColumnType("timestamp with time zone");
        builder.Property(proposal => proposal.RepliedAt).HasColumnType("timestamp with time zone");
        builder.Property(proposal => proposal.CustomerOrderNumber).HasMaxLength(Proposal.MaxCustomerOrderNumber);
        builder.Property(proposal => proposal.CustomerOrderDate).HasColumnType("date");
        builder.Property(proposal => proposal.NotAcceptedReason).HasMaxLength(Proposal.MaxReason);
        builder.Property(proposal => proposal.ReopenReason).HasMaxLength(Proposal.MaxReason);
        builder.Property(proposal => proposal.DecidedAt).HasColumnType("timestamp with time zone");
        builder.Property(proposal => proposal.DecidedByName).HasMaxLength(Proposal.MaxName);
        builder.Property(proposal => proposal.CreatedByName).HasMaxLength(Proposal.MaxName).IsRequired();
        builder.Property(proposal => proposal.Changes).IsRequired();

        builder.HasAlternateKey(proposal => new { proposal.Id, proposal.CompanyId });

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(proposal => new { proposal.RfqId, proposal.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CostSheet>()
            .WithMany()
            .HasForeignKey(proposal => new { proposal.CostSheetId, proposal.CompanyId })
            .HasPrincipalKey(sheet => new { sheet.Id, sheet.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // The number is the company's own, so it is unique in the company whichever branch made it.
        builder.HasIndex(proposal => new { proposal.CompanyId, proposal.Number })
            .IsUnique()
            .HasDatabaseName("ux_proposals_company_number")
            .HasFilter("is_deleted = false");

        // One proposal for an RFQ: what comes after it is its next version, never a second one.
        builder.HasIndex(proposal => proposal.RfqId)
            .IsUnique()
            .HasDatabaseName("ux_proposals_rfq")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class ProposalRevisionConfiguration : IEntityTypeConfiguration<ProposalRevision>
{
    public void Configure(EntityTypeBuilder<ProposalRevision> builder)
    {
        builder.ToTable("proposal_revisions", table =>
        {
            table.HasCheckConstraint("ck_proposal_revisions_number", "number BETWEEN 0 AND 99");
            table.HasCheckConstraint("ck_proposal_revisions_validity_days", "validity_days IS NULL OR validity_days BETWEEN 1 AND 999");
            table.HasCheckConstraint("ck_proposal_revisions_vat_percent", "vat_percent IS NULL OR vat_percent BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_proposal_revisions_words_is_array", "jsonb_typeof(words) = 'array'");
            table.HasCheckConstraint("ck_proposal_revisions_cc_is_array", "jsonb_typeof(cc) = 'array'");
            table.HasCheckConstraint("ck_proposal_revisions_sending", "sending IN ('NotSent', 'Sending', 'Sent', 'Failed', 'Undelivered', 'AnotherWay')");
            table.HasCheckConstraint("ck_proposal_revisions_sent", "(sending IN ('Sent', 'Undelivered', 'AnotherWay')) = (sent_at IS NOT NULL) AND (sent_at IS NULL OR num_nonnulls(sent_by, sent_by_name) = 2)");
            table.HasCheckConstraint("ck_proposal_revisions_sent_way", "(sending = 'AnotherWay') = (sent_way IS NOT NULL)");
            table.HasCheckConstraint("ck_proposal_revisions_attempts", "attempts >= 0 AND resends >= 0");
            table.HasCheckConstraint("ck_proposal_revisions_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");

            // Kept as a whole or not at all: the day, the currency, the numbers of items and what it came to go together, and the sum is right.
            table.HasCheckConstraint(
                "ck_proposal_revisions_kept",
                "num_nonnulls(document_date, currency, item_count, offered_count, total, total_with_vat) IN (0, 6) AND (sending IN ('NotSent', 'Failed') OR document_date IS NOT NULL)");
            table.HasCheckConstraint("ck_proposal_revisions_vat", "(vat_amount IS NOT NULL) = (document_date IS NOT NULL AND vat_percent IS NOT NULL)");
            table.HasCheckConstraint("ck_proposal_revisions_total", "total IS NULL OR total + COALESCE(vat_amount, 0) = total_with_vat");
            table.HasCheckConstraint("ck_proposal_revisions_valid_until", "valid_until IS NULL OR valid_until > document_date");
        });

        builder.Property(revision => revision.ProposalId).IsRequired();
        builder.Property(revision => revision.Number).IsRequired();
        builder.Property(revision => revision.ChangeNote).HasMaxLength(ProposalRevision.MaxChangeNote);
        builder.Property(revision => revision.MadeByName).HasMaxLength(ProposalRevision.MaxName).IsRequired();
        builder.Property(revision => revision.VatPercent).HasColumnType("numeric(6,3)");
        builder.Property(revision => revision.PaymentTerms).HasMaxLength(ProposalRevision.MaxTermsLine);
        builder.Property(revision => revision.DeliveryTerms).HasMaxLength(ProposalRevision.MaxTermsLine);
        builder.Property(revision => revision.ContactName).HasMaxLength(ProposalRevision.MaxContactName);
        builder.Property(revision => revision.WordsJson).HasColumnName("words").HasColumnType("jsonb").IsRequired();
        builder.Property(revision => revision.Recipient).HasMaxLength(ProposalRevision.MaxAddress);
        builder.Property(revision => revision.CcJson).HasColumnName("cc").HasColumnType("jsonb").IsRequired();
        builder.Property(revision => revision.Subject).HasMaxLength(ProposalRevision.MaxSubject);
        builder.Property(revision => revision.Body).HasMaxLength(ProposalRevision.MaxBody);
        builder.Property(revision => revision.Sending).HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(revision => revision.SentWay).HasMaxLength(ProposalRevision.MaxSentWay);
        builder.Property(revision => revision.SentAt).HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.SentByName).HasMaxLength(ProposalRevision.MaxName);
        builder.Property(revision => revision.Attempts).IsRequired();
        builder.Property(revision => revision.Resends).IsRequired();
        builder.Property(revision => revision.ReturnedAt).HasColumnType("timestamp with time zone");
        builder.Property(revision => revision.LastError).HasMaxLength(ProposalRevision.MaxError);
        builder.Property(revision => revision.DocumentDate).HasColumnType("date");
        builder.Property(revision => revision.ValidUntil).HasColumnType("date");
        builder.Property(revision => revision.Currency).HasMaxLength(Rfq.CurrencyLength);
        builder.Property(revision => revision.Total).HasColumnType("numeric(24,3)");
        builder.Property(revision => revision.VatAmount).HasColumnType("numeric(24,3)");
        builder.Property(revision => revision.TotalWithVat).HasColumnType("numeric(24,3)");
        builder.Ignore(revision => revision.RequestId);
        builder.Ignore(revision => revision.CanBeSent);
        builder.Ignore(revision => revision.WasSent);
        builder.Ignore(revision => revision.MailCanChange);

        builder.HasAlternateKey(revision => new { revision.Id, revision.CompanyId });

        builder.HasOne<Proposal>()
            .WithMany()
            .HasForeignKey(revision => new { revision.ProposalId, revision.CompanyId })
            .HasPrincipalKey(proposal => new { proposal.Id, proposal.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(revision => new { revision.ProposalId, revision.Number })
            .IsUnique()
            .HasDatabaseName("ux_proposal_revisions_proposal_number")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class ProposalLineConfiguration : IEntityTypeConfiguration<ProposalLine>
{
    public void Configure(EntityTypeBuilder<ProposalLine> builder)
    {
        builder.ToTable("proposal_lines", table =>
        {
            table.HasCheckConstraint("ck_proposal_lines_number", "number >= 1");
            table.HasCheckConstraint("ck_proposal_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_proposal_lines_delivery_days", "delivery_days IS NULL OR delivery_days >= 0");

            // Offered with its price and what that comes to, or shown as not quoted with neither.
            table.HasCheckConstraint("ck_proposal_lines_price", "num_nonnulls(unit_price, amount) IN (0, 2) AND (unit_price IS NULL OR (unit_price >= 0 AND amount >= 0))");
        });

        builder.Property(line => line.RevisionId).IsRequired();
        builder.Property(line => line.Number).IsRequired();
        builder.Property(line => line.Key).HasMaxLength(ComparisonKeys.MaxLength).IsRequired();
        builder.Property(line => line.CustomerLineReference).HasMaxLength(RfqLine.MaxCustomerLineReference);
        builder.Property(line => line.MaterialNumber).HasMaxLength(RfqLine.MaxMaterialNumber);
        builder.Property(line => line.Description).HasMaxLength(RfqLine.MaxDescription).IsRequired();
        builder.Property(line => line.Specification).HasMaxLength(RfqLine.MaxSpecification);
        builder.Property(line => line.ManufacturerName).HasMaxLength(RfqLine.MaxManufacturerName);
        builder.Property(line => line.PartNumber).HasMaxLength(RfqLine.MaxPartNumber);
        builder.Property(line => line.Quantity).HasColumnType("numeric(18,3)").IsRequired();
        builder.Property(line => line.UnitCode).HasMaxLength(UnitOfMeasure.MaxCode);
        builder.Property(line => line.UnitPrice).HasColumnType("numeric(18,4)");
        builder.Property(line => line.Amount).HasColumnType("numeric(18,3)");

        builder.HasOne<ProposalRevision>()
            .WithMany()
            .HasForeignKey(line => new { line.RevisionId, line.CompanyId })
            .HasPrincipalKey(revision => new { revision.Id, revision.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(line => new { line.RevisionId, line.Number })
            .IsUnique()
            .HasDatabaseName("ux_proposal_lines_revision_number")
            .HasFilter("is_deleted = false");

        builder.HasIndex(line => new { line.RevisionId, line.Key })
            .IsUnique()
            .HasDatabaseName("ux_proposal_lines_revision_key")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class ProposalTermConfiguration : IEntityTypeConfiguration<ProposalTerm>
{
    public void Configure(EntityTypeBuilder<ProposalTerm> builder)
    {
        builder.ToTable("proposal_terms", table => table.HasCheckConstraint("ck_proposal_terms_position", "position >= 1"));

        builder.Property(term => term.RevisionId).IsRequired();
        builder.Property(term => term.Position).IsRequired();
        builder.Property(term => term.Title).HasMaxLength(TermsAndConditions.MaxTitle).IsRequired();
        builder.Property(term => term.Body).HasMaxLength(TermsAndConditions.MaxBody).IsRequired();

        builder.HasOne<ProposalRevision>()
            .WithMany()
            .HasForeignKey(term => new { term.RevisionId, term.CompanyId })
            .HasPrincipalKey(revision => new { revision.Id, revision.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(term => new { term.RevisionId, term.Position })
            .IsUnique()
            .HasDatabaseName("ux_proposal_terms_revision_position")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class ProposalMailConfiguration : IEntityTypeConfiguration<ProposalMail>
{
    public void Configure(EntityTypeBuilder<ProposalMail> builder)
    {
        builder.ToTable("proposal_mails", table =>
        {
            table.HasCheckConstraint("ck_proposal_mails_direction", "direction IN ('Received', 'Sent')");
            table.HasCheckConstraint("ck_proposal_mails_message_id", "direction = 'Sent' OR message_id IS NOT NULL");
            table.HasCheckConstraint("ck_proposal_mails_notes_is_array", "jsonb_typeof(notes) = 'array'");
        });

        builder.Property(mail => mail.ProposalId).IsRequired();
        builder.Property(mail => mail.RevisionId).IsRequired();
        builder.Property(mail => mail.Direction).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(mail => mail.MessageId).HasMaxLength(ProposalMail.MaxMessageId);
        builder.Property(mail => mail.At).HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(mail => mail.SenderName).HasMaxLength(ProposalMail.MaxSenderName);
        builder.Property(mail => mail.SenderAddress).HasMaxLength(ProposalMail.MaxSenderAddress);
        builder.Property(mail => mail.Subject).HasMaxLength(ProposalMail.MaxSubject).IsRequired();
        builder.Property(mail => mail.Text).HasColumnType("text").IsRequired();
        builder.Property(mail => mail.NotesJson).HasColumnName("notes").HasColumnType("jsonb").IsRequired();

        builder.HasAlternateKey(mail => new { mail.Id, mail.CompanyId });

        builder.HasOne<Proposal>()
            .WithMany()
            .HasForeignKey(mail => new { mail.ProposalId, mail.CompanyId })
            .HasPrincipalKey(proposal => new { proposal.Id, proposal.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProposalRevision>()
            .WithMany()
            .HasForeignKey(mail => new { mail.RevisionId, mail.CompanyId })
            .HasPrincipalKey(revision => new { revision.Id, revision.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // One mail is kept once, in the whole organization, here or with a supplier's quotation: whoever files it looks in both.
        builder.HasIndex(mail => mail.MessageId)
            .IsUnique()
            .HasDatabaseName("ux_proposal_mails_message_id")
            .HasFilter("is_deleted = false AND message_id IS NOT NULL");
    }
}

internal sealed class ProposalFileConfiguration : IEntityTypeConfiguration<ProposalFile>
{
    public void Configure(EntityTypeBuilder<ProposalFile> builder)
    {
        builder.ToTable("proposal_files", table =>
        {
            table.HasCheckConstraint("ck_proposal_files_kind", "kind IN ('Mail', 'Person', 'Document', 'Order')");
            table.HasCheckConstraint("ck_proposal_files_owner", "(proposal_id IS NULL) = (revision_id IS NULL) AND (proposal_id IS NOT NULL OR kind = 'Person')");
            table.HasCheckConstraint("ck_proposal_files_mail", "(kind = 'Mail') = (mail_id IS NOT NULL)");
            table.HasCheckConstraint("ck_proposal_files_size", "size_bytes > 0");
            table.HasCheckConstraint("ck_proposal_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
            table.HasCheckConstraint("ck_proposal_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
        });

        builder.Property(file => file.Kind).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(file => file.FileName).HasMaxLength(ProposalFile.MaxFileName).IsRequired();
        builder.Property(file => file.ContentType).HasMaxLength(ProposalFile.MaxContentType).IsRequired();
        builder.Property(file => file.SizeBytes).IsRequired();
        builder.Property(file => file.Checksum).HasMaxLength(ProposalFile.ChecksumLength).IsRequired();
        builder.Property(file => file.StorageName).HasMaxLength(ProposalFile.StorageNameLength).IsRequired();

        builder.HasOne<Proposal>()
            .WithMany()
            .HasForeignKey(file => new { file.ProposalId, file.CompanyId })
            .HasPrincipalKey(proposal => new { proposal.Id, proposal.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProposalRevision>()
            .WithMany()
            .HasForeignKey(file => new { file.RevisionId, file.CompanyId })
            .HasPrincipalKey(revision => new { revision.Id, revision.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProposalMail>()
            .WithMany()
            .HasForeignKey(file => new { file.MailId, file.CompanyId })
            .HasPrincipalKey(mail => new { mail.Id, mail.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(file => file.StorageName).IsUnique().HasDatabaseName("ux_proposal_files_storage_name");
    }
}
