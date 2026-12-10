using CompanyERP.Identity.Domain.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Identity.Infrastructure.Persistence.Configurations;

internal sealed class MailConfigurationConfiguration : IEntityTypeConfiguration<MailConfiguration>
{
    public void Configure(EntityTypeBuilder<MailConfiguration> builder)
    {
        builder.ToTable("mail_configurations");

        builder.Property(configuration => configuration.Key).HasMaxLength(20).IsRequired();
        builder.Property(configuration => configuration.Method).HasMaxLength(20).IsRequired();
        builder.Property(configuration => configuration.SenderAddress).HasMaxLength(254);
        builder.Property(configuration => configuration.SenderName).HasMaxLength(100);
        builder.Property(configuration => configuration.Host).HasMaxLength(253);
        builder.Property(configuration => configuration.Username).HasMaxLength(254);
        builder.Property(configuration => configuration.ProtectedPassword).HasMaxLength(2048);
        builder.Property(configuration => configuration.TenantId).HasMaxLength(100);
        builder.Property(configuration => configuration.ClientId).HasMaxLength(100);
        builder.Property(configuration => configuration.ProtectedClientSecret).HasMaxLength(2048);
        builder.Property(configuration => configuration.ResetSubject).HasMaxLength(200).IsRequired();
        builder.Property(configuration => configuration.ResetBody).HasMaxLength(4000).IsRequired();

        builder.HasIndex(configuration => configuration.Key).IsUnique().HasDatabaseName("ux_mail_configurations_key").HasFilter("is_deleted = false");
    }
}
