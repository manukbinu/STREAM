using CompanyERP.Administration.Domain.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// The bid of an RFQ (docs/adr/0059): its answers, the principal's part and the documents of both. Each row is company-scoped and refers to its RFQ by (rfq_id, company_id), like the lines and files of
// the RFQ, so none can belong to another company's RFQ. A choice is kept as the name of its enum, with a check of its own; what a person typed is checked here too, as it is by the entity.

internal sealed class RfqBidConfiguration : IEntityTypeConfiguration<RfqBid>
{
    public void Configure(EntityTypeBuilder<RfqBid> builder)
    {
        builder.ToTable("rfq_bids", table =>
        {
            table.HasCheckConstraint("ck_rfq_bids_bidding_as", "bidding_as IS NULL OR bidding_as IN ('Agent', 'Direct')");
            table.HasCheckConstraint("ck_rfq_bids_bidder_icv_type", "bidder_icv_type IS NULL OR bidder_icv_type IN ('ServiceProvider', 'GoodsManufacturer')");
            table.HasCheckConstraint("ck_rfq_bids_prequalification", "prequalification IS NULL OR prequalification IN ('Yes', 'Partial', 'No')");
            table.HasCheckConstraint("ck_rfq_bids_local_sourcing", "local_sourcing IS NULL OR local_sourcing IN ('Yes', 'Partial', 'No')");
            table.HasCheckConstraint("ck_rfq_bids_bid_validity_days", "bid_validity_days IS NULL OR bid_validity_days BETWEEN 1 AND 999");
            table.HasCheckConstraint("ck_rfq_bids_bidder_icv_score", "bidder_icv_score IS NULL OR bidder_icv_score BETWEEN 0 AND 100");
        });

        builder.Property(bid => bid.RfqId).IsRequired();
        builder.Property(bid => bid.BiddingAs).HasConversion<string>().HasMaxLength(8);
        builder.Property(bid => bid.SpecialInstructions).HasMaxLength(RfqBid.MaxSpecialInstructions);
        builder.Property(bid => bid.BidderIcvType).HasConversion<string>().HasMaxLength(24);
        builder.Property(bid => bid.BidderIcvScore).HasColumnType("numeric(5,2)");
        builder.Property(bid => bid.IcvCertificateExpiry).HasColumnType("date");
        builder.Property(bid => bid.Prequalification).HasConversion<string>().HasMaxLength(8);
        builder.Property(bid => bid.LocalSourcing).HasConversion<string>().HasMaxLength(8);
        builder.Property(bid => bid.Revision).IsRequired();

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(bid => new { bid.RfqId, bid.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // One bid for an RFQ. Two first saves at once: the index lets one of them in, and the other is told its copy of the bid is out of date.
        builder.HasIndex(bid => bid.RfqId)
            .IsUnique()
            .HasDatabaseName("ux_rfq_bids_rfq")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class RfqPrincipalConfiguration : IEntityTypeConfiguration<RfqPrincipal>
{
    public void Configure(EntityTypeBuilder<RfqPrincipal> builder)
    {
        builder.ToTable("rfq_principals", table =>
        {
            table.HasCheckConstraint("ck_rfq_principals_icv_type", "icv_type IS NULL OR icv_type IN ('ServiceProvider', 'GoodsManufacturer')");
            table.HasCheckConstraint("ck_rfq_principals_structure", "structure IS NULL OR structure IN ('NotApplicable', 'Consortium', 'JointVenture')");
            table.HasCheckConstraint("ck_rfq_principals_icv_score", "icv_score IS NULL OR icv_score BETWEEN 0 AND 100");
        });

        builder.Property(principal => principal.RfqId).IsRequired();
        builder.Property(principal => principal.IcvType).HasConversion<string>().HasMaxLength(24);
        builder.Property(principal => principal.Structure).HasConversion<string>().HasMaxLength(16);
        builder.Property(principal => principal.IcvScore).HasColumnType("numeric(5,2)");
        builder.Property(principal => principal.Revision).IsRequired();

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(principal => new { principal.RfqId, principal.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(principal => principal.RfqId)
            .IsUnique()
            .HasDatabaseName("ux_rfq_principals_rfq")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class RfqBidDocumentConfiguration : IEntityTypeConfiguration<RfqBidDocument>
{
    public void Configure(EntityTypeBuilder<RfqBidDocument> builder)
    {
        builder.ToTable("rfq_bid_documents", table =>
        {
            table.HasCheckConstraint(
                "ck_rfq_bid_documents_kind",
                "kind IN ('TechnicalBid', 'Catalogue', 'TazizDocument', 'TechnicalQualification', 'CommercialQualification', 'PowerOfAttorney', 'IcvCertificate', 'EmiratizationReport', 'Principal', 'TechnicalAdditional', 'IcvAdditional')");

            // Only a principal's or an additional document has a document type, and one that belongs to an RFQ must have it.
            table.HasCheckConstraint(
                "ck_rfq_bid_documents_document_type",
                "(kind IN ('Principal', 'TechnicalAdditional', 'IcvAdditional') OR document_type_id IS NULL) AND (kind NOT IN ('Principal', 'TechnicalAdditional', 'IcvAdditional') OR rfq_id IS NULL OR document_type_id IS NOT NULL)");
            table.HasCheckConstraint("ck_rfq_bid_documents_size", "size_bytes > 0");
            table.HasCheckConstraint("ck_rfq_bid_documents_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
            table.HasCheckConstraint("ck_rfq_bid_documents_checksum", "checksum ~ '^[0-9a-f]{64}$'");
        });

        builder.Property(document => document.Kind).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(document => document.SortOrder).IsRequired();
        builder.Property(document => document.FileName).HasMaxLength(RfqBidDocument.MaxFileName).IsRequired();
        builder.Property(document => document.ContentType).HasMaxLength(RfqBidDocument.MaxContentType).IsRequired();
        builder.Property(document => document.SizeBytes).IsRequired();
        builder.Property(document => document.Checksum).HasMaxLength(RfqBidDocument.ChecksumLength).IsRequired();
        builder.Property(document => document.StorageName).HasMaxLength(RfqBidDocument.StorageNameLength).IsRequired();

        builder.HasOne<Rfq>()
            .WithMany()
            .HasForeignKey(document => new { document.RfqId, document.CompanyId })
            .HasPrincipalKey(rfq => new { rfq.Id, rfq.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<DocumentType>()
            .WithMany()
            .HasForeignKey(document => new { document.DocumentTypeId, document.CompanyId })
            .HasPrincipalKey(type => new { type.Id, type.CompanyId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(document => document.StorageName).IsUnique().HasDatabaseName("ux_rfq_bid_documents_storage_name");
        builder.HasIndex(document => new { document.RfqId, document.SortOrder }).HasDatabaseName("ix_rfq_bid_documents_rfq_sort_order");
    }
}
