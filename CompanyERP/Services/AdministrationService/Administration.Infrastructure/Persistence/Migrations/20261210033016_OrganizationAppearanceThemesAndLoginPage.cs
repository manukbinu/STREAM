using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrganizationAppearanceThemesAndLoginPage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "appearance_policies",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    setting_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    default_value = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    is_locked = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_appearance_policies", x => x.id);
                    table.CheckConstraint("ck_appearance_policies_says_something", "default_value IS NOT NULL OR is_locked");
                });

            migrationBuilder.CreateTable(
                name: "media_assets",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    purpose = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    file_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    content_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    width = table.Column<int>(type: "integer", nullable: false),
                    height = table.Column<int>(type: "integer", nullable: false),
                    storage_path = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_media_assets", x => x.id);
                    table.CheckConstraint("ck_media_assets_checksum", "checksum ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_media_assets_content_type", "content_type IN ('image/png', 'image/jpeg', 'image/webp')");
                    table.CheckConstraint("ck_media_assets_purpose", "purpose IN ('login-logo', 'login-background')");
                    table.CheckConstraint("ck_media_assets_size", "size_bytes > 0 AND width > 0 AND height > 0");
                    table.CheckConstraint("ck_media_assets_storage_path", "storage_path ~ '^[0-9a-f]{32}$'");
                });

            migrationBuilder.CreateTable(
                name: "themes",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    owner_user_id = table.Column<long>(type: "bigint", nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    settings = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_themes", x => x.id);
                    table.CheckConstraint("ck_themes_owner_matches_scope", "(scope = 'personal') = (owner_user_id IS NOT NULL)");
                    table.CheckConstraint("ck_themes_scope", "scope IN ('personal', 'organization')");
                    table.CheckConstraint("ck_themes_settings_is_object", "jsonb_typeof(settings) = 'object'");
                });

            migrationBuilder.CreateTable(
                name: "login_page_settings",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    headline = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    message = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    accent_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    background_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    logo_asset_id = table.Column<long>(type: "bigint", nullable: true),
                    background_asset_id = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_login_page_settings", x => x.id);
                    table.ForeignKey(
                        name: "fk_login_page_settings_background_asset",
                        column: x => x.background_asset_id,
                        principalSchema: "administration",
                        principalTable: "media_assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_login_page_settings_logo_asset",
                        column: x => x.logo_asset_id,
                        principalSchema: "administration",
                        principalTable: "media_assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_appearance_policies_setting_key",
                schema: "administration",
                table: "appearance_policies",
                column: "setting_key",
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_login_page_settings_background_asset_id",
                schema: "administration",
                table: "login_page_settings",
                column: "background_asset_id");

            migrationBuilder.CreateIndex(
                name: "ix_login_page_settings_logo_asset_id",
                schema: "administration",
                table: "login_page_settings",
                column: "logo_asset_id");

            migrationBuilder.CreateIndex(
                name: "ux_login_page_settings_one_live_row",
                schema: "administration",
                table: "login_page_settings",
                column: "is_deleted",
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_media_assets_storage_path",
                schema: "administration",
                table: "media_assets",
                column: "storage_path",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_themes_owner_name",
                schema: "administration",
                table: "themes",
                columns: new[] { "owner_user_id", "normalized_name" },
                unique: true,
                filter: "is_deleted = false")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "appearance_policies",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "login_page_settings",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "themes",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "media_assets",
                schema: "administration");
        }
    }
}
