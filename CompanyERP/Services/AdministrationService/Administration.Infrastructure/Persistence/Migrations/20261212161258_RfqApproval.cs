using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RfqApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "approver_role_id",
                schema: "administration",
                table: "rfqs",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "approver_role_name",
                schema: "administration",
                table: "rfqs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "return_reason",
                schema: "administration",
                table: "rfqs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "status_changed_at",
                schema: "administration",
                table: "rfqs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "status_changed_by",
                schema: "administration",
                table: "rfqs",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status_changed_by_name",
                schema: "administration",
                table: "rfqs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "notifications",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    target_company_id = table.Column<long>(type: "bigint", nullable: false),
                    target_branch_id = table.Column<long>(type: "bigint", nullable: true),
                    user_id = table.Column<long>(type: "bigint", nullable: true),
                    role_id = table.Column<long>(type: "bigint", nullable: true),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    link = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    record_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    record_id = table.Column<long>(type: "bigint", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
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
                    table.PrimaryKey("pk_notifications", x => x.id);
                    table.CheckConstraint("ck_notifications_one_addressee", "(user_id IS NULL) <> (role_id IS NULL)");
                });

            migrationBuilder.CreateTable(
                name: "rfq_settings",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    approver_role_id = table.Column<long>(type: "bigint", nullable: true),
                    approver_role_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    company_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfq_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "notification_reads",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    notification_id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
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
                    table.PrimaryKey("pk_notification_reads", x => x.id);
                    table.ForeignKey(
                        name: "fk_notification_reads_notifications_notification_id",
                        column: x => x.notification_id,
                        principalSchema: "administration",
                        principalTable: "notifications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notification_reads_user",
                schema: "administration",
                table: "notification_reads",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_notification_reads_notification_user",
                schema: "administration",
                table: "notification_reads",
                columns: new[] { "notification_id", "user_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_record",
                schema: "administration",
                table: "notifications",
                columns: new[] { "record_type", "record_id" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_role_company",
                schema: "administration",
                table: "notifications",
                columns: new[] { "role_id", "target_company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_user_company",
                schema: "administration",
                table: "notifications",
                columns: new[] { "user_id", "target_company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_rfq_settings_company_id",
                schema: "administration",
                table: "rfq_settings",
                column: "company_id",
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notification_reads",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "rfq_settings",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "notifications",
                schema: "administration");

            migrationBuilder.DropColumn(
                name: "approver_role_id",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "approver_role_name",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "return_reason",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "status_changed_at",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "status_changed_by",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "status_changed_by_name",
                schema: "administration",
                table: "rfqs");
        }
    }
}
