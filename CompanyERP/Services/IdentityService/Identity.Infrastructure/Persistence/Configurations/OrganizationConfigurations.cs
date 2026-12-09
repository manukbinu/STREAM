using CompanyERP.Identity.Domain.Organization;
using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Identity.Infrastructure.Persistence.Configurations;

/// <summary>
/// Identity's copy of Administration's companies. The id is the company's own (the context turns id generation off for the copies). A code is not unique here: the
/// source decides what may be used twice, and a copy that refused an event the source accepted would be a copy that is wrong.
/// </summary>
internal sealed class OrgCompanyConfiguration : IEntityTypeConfiguration<OrgCompany>
{
    public void Configure(EntityTypeBuilder<OrgCompany> builder)
    {
        builder.ToTable("org_companies");

        builder.Property(company => company.Code).HasMaxLength(50).IsRequired();
        builder.Property(company => company.Name).HasMaxLength(200).IsRequired();
        builder.Property(company => company.IsActive).IsRequired();
        builder.Property(company => company.IsSourceDeleted).IsRequired().HasDefaultValue(false);
        builder.Property(company => company.SourceChangedAt).IsRequired();
    }
}

internal sealed class OrgBranchConfiguration : IEntityTypeConfiguration<OrgBranch>
{
    public void Configure(EntityTypeBuilder<OrgBranch> builder)
    {
        builder.ToTable("org_branches");

        builder.Property(branch => branch.Code).HasMaxLength(50).IsRequired();
        builder.Property(branch => branch.Name).HasMaxLength(200).IsRequired();
        builder.Property(branch => branch.IsActive).IsRequired();
        builder.Property(branch => branch.IsSourceDeleted).IsRequired().HasDefaultValue(false);
        builder.Property(branch => branch.SourceChangedAt).IsRequired();

        builder.HasOne<OrgCompany>().WithMany().HasForeignKey(branch => branch.OrgCompanyId).OnDelete(DeleteBehavior.Restrict);

        // (id, company) is a key so that a person's access to a branch can say, in the database, that the branch is one of that company's.
        builder.HasAlternateKey(branch => new { branch.Id, branch.OrgCompanyId });
    }
}

internal sealed class UserOrgAccessConfiguration : IEntityTypeConfiguration<UserOrgAccess>
{
    public void Configure(EntityTypeBuilder<UserOrgAccess> builder)
    {
        builder.ToTable("user_org_access");

        builder.HasOne<User>().WithMany().HasForeignKey(access => access.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrgCompany>().WithMany().HasForeignKey(access => access.OrgCompanyId).OnDelete(DeleteBehavior.Restrict);

        // (branch, company) -> (id, company): the branch is one of that company's. With no branch the row is every branch, and only the company key applies.
        builder.HasOne<OrgBranch>()
            .WithMany()
            .HasForeignKey(access => new { access.OrgBranchId, access.OrgCompanyId })
            .HasPrincipalKey(branch => new { branch.Id, branch.OrgCompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // A person has a company once, and a branch of it once. "No branch" is one value, not many (a plain unique index treats every null as different),
        // so it is its own index. Deleted rows are not counted: giving access back after taking it away adds a row.
        builder.HasIndex(access => new { access.UserId, access.OrgCompanyId, access.OrgBranchId })
            .IsUnique()
            .HasDatabaseName("ux_user_org_access_user_company_branch")
            .HasFilter("is_deleted = false AND org_branch_id IS NOT NULL");

        builder.HasIndex(access => new { access.UserId, access.OrgCompanyId })
            .IsUnique()
            .HasDatabaseName("ux_user_org_access_user_company")
            .HasFilter("is_deleted = false AND org_branch_id IS NULL");
    }
}
