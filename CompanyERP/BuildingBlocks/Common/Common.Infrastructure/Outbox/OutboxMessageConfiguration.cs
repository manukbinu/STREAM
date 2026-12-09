using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Common.Infrastructure.Outbox;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(message => message.Id);

        builder.Property(message => message.EventId).IsRequired();
        builder.Property(message => message.Destination).HasMaxLength(64).IsRequired();
        builder.Property(message => message.Type).HasMaxLength(128).IsRequired();
        builder.Property(message => message.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(message => message.OccurredAt).HasColumnType("timestamp with time zone");
        builder.Property(message => message.Status).HasColumnType("smallint");
        builder.Property(message => message.NextAttemptAt).HasColumnType("timestamp with time zone");
        builder.Property(message => message.LastError).HasMaxLength(1000);
        builder.Property(message => message.ProcessedAt).HasColumnType("timestamp with time zone");

        // One row per event and destination.
        builder.HasIndex(message => new { message.Destination, message.EventId }).IsUnique();

        // The dispatcher's poll: only pending rows, and there are normally very few of them.
        builder.HasIndex(message => new { message.Destination, message.NextAttemptAt })
            .HasDatabaseName("ix_outbox_messages_due")
            .HasFilter("status = 0 AND is_deleted = false");
    }
}
