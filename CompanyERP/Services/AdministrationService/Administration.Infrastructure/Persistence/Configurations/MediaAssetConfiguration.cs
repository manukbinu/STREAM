using CompanyERP.Administration.Domain.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyERP.Administration.Infrastructure.Persistence.Configurations;

internal sealed class MediaAssetConfiguration : IEntityTypeConfiguration<MediaAsset>
{
    public void Configure(EntityTypeBuilder<MediaAsset> builder)
    {
        builder.ToTable("media_assets", table =>
        {
            table.HasCheckConstraint("ck_media_assets_purpose", "purpose IN ('login-logo', 'login-background')");
            table.HasCheckConstraint("ck_media_assets_content_type", "content_type IN ('image/png', 'image/jpeg', 'image/webp')");
            table.HasCheckConstraint("ck_media_assets_size", "size_bytes > 0 AND width > 0 AND height > 0");

            // Where a file is, and what it is, can only be what the store makes: a random name of 32 hexadecimal digits (never a path), and the SHA-256 of the bytes in 64.
            table.HasCheckConstraint("ck_media_assets_storage_path", "storage_path ~ '^[0-9a-f]{32}$'");
            table.HasCheckConstraint("ck_media_assets_checksum", "checksum ~ '^[0-9a-f]{64}$'");
        });

        builder.Property(asset => asset.Purpose).HasMaxLength(32).IsRequired();
        builder.Property(asset => asset.FileName).HasMaxLength(MediaFileNames.MaxLength).IsRequired();
        builder.Property(asset => asset.ContentType).HasMaxLength(32).IsRequired();
        builder.Property(asset => asset.SizeBytes).IsRequired();
        builder.Property(asset => asset.Checksum).HasMaxLength(64).IsRequired();
        builder.Property(asset => asset.Width).IsRequired();
        builder.Property(asset => asset.Height).IsRequired();
        builder.Property(asset => asset.StoragePath).HasMaxLength(32).IsRequired();

        // A file belongs to one row for ever, deleted rows included: a name is never made twice.
        builder.HasIndex(asset => asset.StoragePath).IsUnique().HasDatabaseName("ux_media_assets_storage_path");
    }
}
