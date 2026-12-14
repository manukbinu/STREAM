using CompanyERP.Identity.Domain.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserMailAccountConfiguration : IEntityTypeConfiguration<UserMailAccount>
{
    public void Configure(EntityTypeBuilder<UserMailAccount> builder)
    {
        builder.ToTable("user_mail_accounts", table => table.HasCheckConstraint("ck_user_mail_accounts_port", "port between 1 and 65535"));

        builder.Property(account => account.UserId).IsRequired();
        builder.Property(account => account.Address).HasMaxLength(254).IsRequired();
        builder.Property(account => account.SenderName).HasMaxLength(100).IsRequired();
        builder.Property(account => account.Username).HasMaxLength(254);
        builder.Property(account => account.ProtectedPassword).HasMaxLength(2048);
        builder.Property(account => account.OwnServer).IsRequired().HasDefaultValue(false);
        builder.Property(account => account.Host).HasMaxLength(253);
        builder.Property(account => account.Port).IsRequired().HasDefaultValue(587);
        builder.Property(account => account.UseTls).IsRequired().HasDefaultValue(true);
        builder.Property(account => account.CodeHash).HasMaxLength(64);

        builder.HasIndex(account => account.UserId).IsUnique().HasDatabaseName("ux_user_mail_accounts_user").HasFilter("is_deleted = false");
        builder.HasOne<CompanyERP.Identity.Domain.Users.User>().WithMany().HasForeignKey(account => account.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MailDispatchConfiguration : IEntityTypeConfiguration<MailDispatch>
{
    public void Configure(EntityTypeBuilder<MailDispatch> builder)
    {
        builder.ToTable("mail_dispatches", table => table.HasCheckConstraint("ck_mail_dispatches_status", "status in ('sending', 'sent', 'failed')"));

        builder.Property(dispatch => dispatch.SenderUserId).IsRequired();
        builder.Property(dispatch => dispatch.RequestId).HasMaxLength(100).IsRequired();
        builder.Property(dispatch => dispatch.Status).HasMaxLength(10).IsRequired();
        builder.Property(dispatch => dispatch.FailureReason).HasMaxLength(MailDispatch.MaxReason);

        builder.HasIndex(dispatch => new { dispatch.SenderUserId, dispatch.RequestId }).IsUnique().HasDatabaseName("ux_mail_dispatches_sender_request").HasFilter("is_deleted = false");
        builder.HasOne<CompanyERP.Identity.Domain.Users.User>().WithMany().HasForeignKey(dispatch => dispatch.SenderUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
