using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CompanyERP.Audit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "activity");

            migrationBuilder.CreateTable(
                name: "activity_logs",
                schema: "activity",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'1000', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: true),
                    username = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    company_id = table.Column<long>(type: "bigint", nullable: true),
                    branch_id = table.Column<long>(type: "bigint", nullable: true),
                    activity_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    module_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    section_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    entity_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    record_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    action_description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    old_values = table.Column<string>(type: "jsonb", nullable: true),
                    new_values = table.Column<string>(type: "jsonb", nullable: true),
                    activity_date_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    browser_information = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    device_information = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    request_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    correlation_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    additional_metadata = table.Column<string>(type: "jsonb", nullable: true),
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
                    table.PrimaryKey("pk_activity_logs", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_activity_logs_correlation",
                schema: "activity",
                table: "activity_logs",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "ix_activity_logs_module",
                schema: "activity",
                table: "activity_logs",
                columns: new[] { "module_name", "section_name", "activity_date_time" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ix_activity_logs_org",
                schema: "activity",
                table: "activity_logs",
                columns: new[] { "company_id", "branch_id", "activity_date_time" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ix_activity_logs_record",
                schema: "activity",
                table: "activity_logs",
                columns: new[] { "entity_name", "record_id", "activity_date_time" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ix_activity_logs_time",
                schema: "activity",
                table: "activity_logs",
                columns: new[] { "activity_date_time", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_activity_logs_type",
                schema: "activity",
                table: "activity_logs",
                columns: new[] { "activity_type", "activity_date_time" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_activity_logs_user",
                schema: "activity",
                table: "activity_logs",
                columns: new[] { "user_id", "activity_date_time" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ux_activity_logs_event",
                schema: "activity",
                table: "activity_logs",
                columns: new[] { "source_service", "event_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "activity_logs",
                schema: "activity");
        }
    }
}
