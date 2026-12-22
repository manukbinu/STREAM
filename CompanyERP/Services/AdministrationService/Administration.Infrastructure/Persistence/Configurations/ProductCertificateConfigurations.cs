using CompanyERP.Administration.Domain.Operations;
using CompanyERP.Administration.Domain.Procurement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

// The product certificates of a company (docs/adr/0065): company data, like the other Procurement masters. A certificate is unique in the company by its code and by its name among
// live rows. What belongs to it (the groups it is for) and what asks for it (a line of an RFQ) refers to it by (parent_id, company_id), so no row can belong to another company's entry.

internal sealed class ProductCertificateConfiguration : IEntityTypeConfiguration<ProductCertificate>
{
    public void Configure(EntityTypeBuilder<ProductCertificate> builder)
    {
        builder.ToTable("product_certificates");

        builder.Property(certificate => certificate.Code).HasMaxLength(ProductCertificate.MaxCode).IsRequired();
        builder.Property(certificate => certificate.NormalizedCode).HasMaxLength(ProductCertificate.MaxCode).IsRequired();
        builder.Property(certificate => certificate.Name).HasMaxLength(ProductCertificate.MaxName).IsRequired();
        builder.Property(certificate => certificate.NormalizedName).HasMaxLength(ProductCertificate.MaxName).IsRequired();
        builder.Property(certificate => certificate.Description).HasMaxLength(ProductCertificate.MaxDescription);
        builder.Property(certificate => certificate.Remarks).HasMaxLength(ProductCertificate.MaxRemarks);
        builder.Property(certificate => certificate.IsActive).IsRequired();
        builder.Property(certificate => certificate.Revision).IsRequired();

        builder.HasAlternateKey(certificate => new { certificate.Id, certificate.CompanyId });

        builder.HasIndex(certificate => new { certificate.CompanyId, certificate.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_product_certificates_company_code")
            .HasFilter("is_deleted = false");

        builder.HasIndex(certificate => new { certificate.CompanyId, certificate.NormalizedName })
            .IsUnique()
            .HasDatabaseName("ux_product_certificates_company_name")
            .HasFilter("is_deleted = false");
    }
}

internal sealed class ProductCertificateGroupConfiguration : IEntityTypeConfiguration<ProductCertificateGroup>
{
    public void Configure(EntityTypeBuilder<ProductCertificateGroup> builder)
    {
        builder.ToTable("product_certificate_groups");

        builder.Property(link => link.CertificateId).IsRequired();
        builder.Property(link => link.ProductGroupId).IsRequired();

        builder.HasOne<ProductCertificate>()
            .WithMany()
            .HasForeignKey(link => new { link.CertificateId, link.CompanyId })
            .HasPrincipalKey(certificate => new { certificate.Id, certificate.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductGroup>()
            .WithMany()
            .HasForeignKey(link => new { link.ProductGroupId, link.CompanyId })
            .HasPrincipalKey(group => new { group.Id, group.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(link => new { link.CertificateId, link.ProductGroupId })
            .IsUnique()
            .HasDatabaseName("ux_product_certificate_groups_certificate_group")
            .HasFilter("is_deleted = false");

        builder.HasIndex(link => link.ProductGroupId).HasDatabaseName("ix_product_certificate_groups_group");
    }
}

internal sealed class RfqLineCertificateConfiguration : IEntityTypeConfiguration<RfqLineCertificate>
{
    public void Configure(EntityTypeBuilder<RfqLineCertificate> builder)
    {
        builder.ToTable("rfq_line_certificates");

        builder.Property(link => link.RfqLineId).IsRequired();
        builder.Property(link => link.CertificateId).IsRequired();

        builder.HasOne<RfqLine>()
            .WithMany()
            .HasForeignKey(link => new { link.RfqLineId, link.CompanyId })
            .HasPrincipalKey(line => new { line.Id, line.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductCertificate>()
            .WithMany()
            .HasForeignKey(link => new { link.CertificateId, link.CompanyId })
            .HasPrincipalKey(certificate => new { certificate.Id, certificate.CompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(link => new { link.RfqLineId, link.CertificateId })
            .IsUnique()
            .HasDatabaseName("ux_rfq_line_certificates_line_certificate")
            .HasFilter("is_deleted = false");

        builder.HasIndex(link => link.CertificateId).HasDatabaseName("ix_rfq_line_certificates_certificate");
    }
}
