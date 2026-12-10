using CompanyERP.Administration.Domain.LoginPage;
using CompanyERP.Administration.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class LoginPageSettingsConfiguration : IEntityTypeConfiguration<LoginPageSettings>
{
    public void Configure(EntityTypeBuilder<LoginPageSettings> builder)
    {
        builder.ToTable("login_page_settings");

        builder.Property(page => page.Headline).HasMaxLength(LoginPageRules.MaxHeadline);
        builder.Property(page => page.Message).HasMaxLength(LoginPageRules.MaxMessage);
        builder.Property(page => page.AccentColor).HasMaxLength(7);
        builder.Property(page => page.BackgroundColor).HasMaxLength(7);

        // The pictures are rows of the same service, so these are real keys. Rows are never physically deleted, so a picture that was replaced is still a row.
        builder.HasOne<MediaAsset>().WithMany().HasForeignKey(page => page.LogoAssetId).HasConstraintName("fk_login_page_settings_logo_asset").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MediaAsset>().WithMany().HasForeignKey(page => page.BackgroundAssetId).HasConstraintName("fk_login_page_settings_background_asset").OnDelete(DeleteBehavior.Restrict);

        // There is one sign-in page: every live row has is_deleted = false, so a unique index over it lets one live row exist, and a second is refused by the database.
        builder.HasIndex(page => page.IsDeleted)
            .IsUnique()
            .HasDatabaseName("ux_login_page_settings_one_live_row")
            .HasFilter("is_deleted = false");
    }
}
