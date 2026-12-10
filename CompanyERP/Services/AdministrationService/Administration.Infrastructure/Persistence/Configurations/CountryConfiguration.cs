using CompanyERP.Administration.Domain.Countries;
using CompanyERP.Administration.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class CountryConfiguration : IEntityTypeConfiguration<Country>
{
    public void Configure(EntityTypeBuilder<Country> builder)
    {
        builder.ToTable("countries");

        builder.Property(country => country.Code).HasMaxLength(OrgText.CountryCodeLength).IsRequired();
        builder.Property(country => country.Name).HasMaxLength(Country.MaxName).IsRequired();
        builder.Property(country => country.Alpha3Code).HasMaxLength(Country.Alpha3Length).HasColumnName("alpha3_code");
        builder.Property(country => country.DialingCode).HasMaxLength(Country.MaxDialingCode);
        builder.Property(country => country.CurrencyCode).HasMaxLength(Country.CurrencyLength);
        builder.Property(country => country.IsActive).IsRequired();

        // A deleted country's code can be used again, so uniqueness only covers live rows.
        builder.HasIndex(country => country.Code)
            .IsUnique()
            .HasDatabaseName("ux_countries_code")
            .HasFilter("is_deleted = false");
    }
}
