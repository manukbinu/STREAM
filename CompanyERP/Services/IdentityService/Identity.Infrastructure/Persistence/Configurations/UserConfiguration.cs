using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");

        builder.Property(user => user.Username).HasMaxLength(100).IsRequired();
        builder.Property(user => user.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(user => user.IsActive).IsRequired();
        builder.Property(user => user.IsSystem).IsRequired();

        // A deleted user's name can be used again, so uniqueness only covers live rows.
        builder.HasIndex(user => user.Username)
            .IsUnique()
            .HasDatabaseName("ux_users_username")
            .HasFilter("is_deleted = false");
    }
}
