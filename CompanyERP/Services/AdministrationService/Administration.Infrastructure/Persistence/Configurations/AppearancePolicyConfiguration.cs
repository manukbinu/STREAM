using CompanyERP.Administration.Domain.Preferences;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class AppearancePolicyConfiguration : IEntityTypeConfiguration<AppearancePolicy>
{
    public void Configure(EntityTypeBuilder<AppearancePolicy> builder)
    {
        // A row that says nothing (no value, not locked) is not a row: the organization says nothing about that setting.
        builder.ToTable("appearance_policies", table =>
            table.HasCheckConstraint("ck_appearance_policies_says_something", "default_value IS NOT NULL OR is_locked"));

        builder.Property(policy => policy.SettingKey).HasMaxLength(64).IsRequired();
        builder.Property(policy => policy.DefaultValue).HasMaxLength(64);
        builder.Property(policy => policy.IsLocked).IsRequired();

        // One live row per setting.
        builder.HasIndex(policy => policy.SettingKey)
            .IsUnique()
            .HasDatabaseName("ux_appearance_policies_setting_key")
            .HasFilter("is_deleted = false");
    }
}
