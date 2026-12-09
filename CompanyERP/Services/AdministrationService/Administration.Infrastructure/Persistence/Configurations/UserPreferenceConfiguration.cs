using CompanyERP.Administration.Domain.Preferences;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class UserPreferenceConfiguration : IEntityTypeConfiguration<UserPreference>
{
    public void Configure(EntityTypeBuilder<UserPreference> builder)
    {
        builder.ToTable("user_preferences", table =>
            table.HasCheckConstraint("ck_user_preferences_settings_is_object", "jsonb_typeof(settings) = 'object'"));

        // user_id names a user of the Identity service. It is a plain column, not a foreign key: no key crosses a service boundary.
        builder.Property(preference => preference.UserId).IsRequired();
        builder.Property(preference => preference.Settings).HasColumnType("jsonb").IsRequired();

        // One live row per person. A person who has reset their choices and then chosen again has a new row beside the deleted one.
        builder.HasIndex(preference => preference.UserId)
            .IsUnique()
            .HasDatabaseName("ux_user_preferences_user_id")
            .HasFilter("is_deleted = false");
    }
}
