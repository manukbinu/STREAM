using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("branches");

        builder.Property(branch => branch.Code).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(branch => branch.NormalizedCode).HasMaxLength(OrgText.MaxCode).IsRequired();
        builder.Property(branch => branch.Name).HasMaxLength(OrgText.MaxName).IsRequired();
        builder.Property(branch => branch.Email).HasMaxLength(OrgText.MaxEmail);
        builder.Property(branch => branch.Phone).HasMaxLength(OrgText.MaxPhone);
        builder.Property(branch => branch.AddressLine1).HasMaxLength(OrgText.MaxAddressLine);
        builder.Property(branch => branch.AddressLine2).HasMaxLength(OrgText.MaxAddressLine);
        builder.Property(branch => branch.City).HasMaxLength(OrgText.MaxCity);
        builder.Property(branch => branch.State).HasMaxLength(OrgText.MaxState);
        builder.Property(branch => branch.PostalCode).HasMaxLength(OrgText.MaxPostalCode);
        builder.Property(branch => branch.CountryCode).HasMaxLength(OrgText.CountryCodeLength);
        builder.Property(branch => branch.IsActive).IsRequired();

        // company_id (its column, its index and its filter) comes from CompanyEntity through the platform, which stamps it when the row is inserted. There is no
        // foreign key to companies on purpose: with one, EF Core sees an unset key (the company is not named until the platform stamps it) and fills it
        // from the company key's sequence, which is a number that belongs to nobody. What a branch's company can be is decided by the context middleware
        // (the person works in it) and the write guard (a new row names no other company), and the company filter keeps every read inside it.

        // The code is unique within its company among live branches, whatever the case.
        builder.HasIndex(branch => new { branch.CompanyId, branch.NormalizedCode })
            .IsUnique()
            .HasDatabaseName("ux_branches_company_id_normalized_code")
            .HasFilter("is_deleted = false");
    }
}
