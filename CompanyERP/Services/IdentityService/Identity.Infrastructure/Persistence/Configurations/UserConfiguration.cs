using CompanyERP.Identity.Domain.Organization;
using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        // A default branch needs a default company. (The two foreign keys below say that the branch is the company's, but a key with a null in it is not
        // checked, so a branch without a company would pass them.)
        builder.ToTable("users", table => table.HasCheckConstraint("ck_users_default_branch_has_company", "default_branch_id IS NULL OR default_company_id IS NOT NULL"));

        builder.Property(user => user.Username).HasMaxLength(100).IsRequired();
        builder.Property(user => user.NormalizedUsername).HasMaxLength(100).IsRequired();
        builder.Property(user => user.Email).HasMaxLength(254);
        builder.Property(user => user.NormalizedEmail).HasMaxLength(254);
        builder.Property(user => user.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(user => user.PasswordHash).HasMaxLength(512);
        builder.Property(user => user.IsActive).IsRequired();
        builder.Property(user => user.IsSystem).IsRequired();
        builder.Property(user => user.MustChangePassword).IsRequired().HasDefaultValue(false);
        builder.Property(user => user.FailedLoginCount).IsRequired().HasDefaultValue(0);
        builder.Property(user => user.HasAllCompaniesAccess).IsRequired().HasDefaultValue(false);

        // Where the person starts working. Both are references to the copies of Administration's companies and branches, so they cannot name something that does not exist.
        builder.HasOne<OrgCompany>().WithMany().HasForeignKey(user => user.DefaultCompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrgBranch>()
            .WithMany()
            .HasForeignKey(user => new { user.DefaultBranchId, user.DefaultCompanyId })
            .HasPrincipalKey(branch => new { branch.Id, branch.OrgCompanyId })
            .OnDelete(DeleteBehavior.Restrict);

        // A deleted user's name and address can be used again, so uniqueness only covers live rows. Both are compared in their
        // normalized (upper-case) form, which makes "Ada" and "ADA" the same person.
        builder.HasIndex(user => user.NormalizedUsername)
            .IsUnique()
            .HasDatabaseName("ux_users_normalized_username")
            .HasFilter("is_deleted = false");

        builder.HasIndex(user => user.NormalizedEmail)
            .IsUnique()
            .HasDatabaseName("ux_users_normalized_email")
            .HasFilter("is_deleted = false AND normalized_email IS NOT NULL");
    }
}

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions");

        builder.Property(session => session.IpAddress).HasMaxLength(64);
        builder.Property(session => session.UserAgent).HasMaxLength(512);
        builder.Property(session => session.RevokedReason).HasMaxLength(64);

        builder.HasOne<User>().WithMany().HasForeignKey(session => session.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(session => session.UserId).HasDatabaseName("ix_user_sessions_user_id");
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");

        builder.Property(token => token.TokenHash).HasColumnType("character(64)").IsRequired();

        builder.HasOne<UserSession>().WithMany().HasForeignKey(token => token.SessionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RefreshToken>().WithMany().HasForeignKey(token => token.ParentId).OnDelete(DeleteBehavior.Restrict);

        // Looked up on every refresh. Unique over every row, deleted or not: a token value is never reused.
        builder.HasIndex(token => token.TokenHash).IsUnique().HasDatabaseName("ux_refresh_tokens_token_hash");
        builder.HasIndex(token => token.SessionId).HasDatabaseName("ix_refresh_tokens_session_id");
    }
}

internal sealed class PasswordResetTokenConfiguration : IEntityTypeConfiguration<PasswordResetToken>
{
    public void Configure(EntityTypeBuilder<PasswordResetToken> builder)
    {
        builder.ToTable("password_reset_tokens");

        builder.Property(token => token.TokenHash).HasColumnType("character(64)").IsRequired();
        builder.Property(token => token.AccountStamp).HasColumnType("character(64)").IsRequired();

        builder.HasOne<User>().WithMany().HasForeignKey(token => token.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(token => token.TokenHash).IsUnique().HasDatabaseName("ux_password_reset_tokens_token_hash");
        builder.HasIndex(token => token.UserId).HasDatabaseName("ix_password_reset_tokens_user_id");
    }
}
