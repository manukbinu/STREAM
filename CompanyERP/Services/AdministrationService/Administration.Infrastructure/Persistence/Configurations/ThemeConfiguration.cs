using CompanyERP.Administration.Domain.Themes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class ThemeConfiguration : IEntityTypeConfiguration<Theme>
{
    public void Configure(EntityTypeBuilder<Theme> builder)
    {
        builder.ToTable("themes", table =>
        {
            table.HasCheckConstraint("ck_themes_scope", "scope IN ('personal', 'organization')");

            // Whose a theme is and what kind it is cannot disagree: a person's own theme has its person, and the organization's has none.
            table.HasCheckConstraint("ck_themes_owner_matches_scope", "(scope = 'personal') = (owner_user_id IS NOT NULL)");
            table.HasCheckConstraint("ck_themes_settings_is_object", "jsonb_typeof(settings) = 'object'");
        });

        builder.Property(theme => theme.Scope).HasMaxLength(16).IsRequired();

        // owner_user_id names a user of the Identity service. It is a plain column, not a foreign key: no key crosses a service boundary.
        builder.Property(theme => theme.OwnerUserId);
        builder.Property(theme => theme.Name).HasMaxLength(ThemeRules.MaxName).IsRequired();
        builder.Property(theme => theme.NormalizedName).HasMaxLength(ThemeRules.MaxName).IsRequired();
        builder.Property(theme => theme.Settings).HasColumnType("jsonb").IsRequired();

        // A name is one name whatever its case, for one owner: a person's own themes, or (the owner being nobody) the organization's. NULLS NOT DISTINCT is what makes "nobody"
        // an owner like any other.
        builder.HasIndex(theme => new { theme.OwnerUserId, theme.NormalizedName })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasDatabaseName("ux_themes_owner_name")
            .HasFilter("is_deleted = false");
    }
}
