using CompanyERP.Administration.Domain.Companies;
using CompanyERP.Administration.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("companies");

        builder.Property(company => company.Code).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(company => company.NormalizedCode).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(company => company.Name).HasMaxLength(OrgText.MaxName).IsRequired();
        builder.Property(company => company.LegalName).HasMaxLength(OrgText.MaxLegalName);
        builder.Property(company => company.RegistrationNumber).HasMaxLength(OrgText.MaxRegistrationNumber);
        builder.Property(company => company.TaxNumber).HasMaxLength(OrgText.MaxTaxNumber);
        builder.Property(company => company.Email).HasMaxLength(OrgText.MaxEmail);
        builder.Property(company => company.Phone).HasMaxLength(OrgText.MaxPhone);
        builder.Property(company => company.Website).HasMaxLength(OrgText.MaxWebsite);
        builder.Property(company => company.AddressLine1).HasMaxLength(OrgText.MaxAddressLine);
        builder.Property(company => company.AddressLine2).HasMaxLength(OrgText.MaxAddressLine);
        builder.Property(company => company.City).HasMaxLength(OrgText.MaxCity);
        builder.Property(company => company.State).HasMaxLength(OrgText.MaxState);
        builder.Property(company => company.PostalCode).HasMaxLength(OrgText.MaxPostalCode);
        builder.Property(company => company.CountryCode).HasMaxLength(OrgText.CountryCodeLength);
        builder.Property(company => company.TimeZone).HasMaxLength(OrgText.MaxTimeZone);
        builder.Property(company => company.IsActive).IsRequired();

        // A deleted company's code can be used again, so uniqueness only covers live rows. It is compared in its normalized (upper-case) form, which makes
        // "abc" and "ABC" the same company.
        builder.HasIndex(company => company.NormalizedCode)
            .IsUnique()
            .HasDatabaseName("ux_companies_normalized_code")
            .HasFilter("is_deleted = false");
    }
}
