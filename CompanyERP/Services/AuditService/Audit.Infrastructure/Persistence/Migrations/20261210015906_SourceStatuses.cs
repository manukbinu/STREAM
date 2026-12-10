using System;
using CompanyERP.Common.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CompanyERP.Audit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SourceStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "source_statuses",
                schema: "activity",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:IdentitySequenceOptions", "'1000', '1', '', '', 'False', '1'")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    service = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    pending = table.Column<int>(type: "integer", nullable: false),
                    parked = table.Column<int>(type: "integer", nullable: false),
                    oldest_pending_seconds = table.Column<long>(type: "bigint", nullable: false),
                    last_delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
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
                    table.PrimaryKey("pk_source_statuses", x => x.id);
                });

            // The log is only ever appended to, and the application role has INSERT and SELECT on it and nothing more. This table is the other kind: the latest report of each
            // service, replaced by the next one, so the role may also UPDATE it. It still may not DELETE from it, truncate it, or touch the log.
            migrationBuilder.Sql($"GRANT UPDATE ON TABLE activity.source_statuses TO {DatabaseRoles.ActivityApp}");

            // The append-only trigger of the log covers each row that is updated or deleted. A TRUNCATE touches no row, so the owner could still empty the whole log with
            // one statement; this refuses it too, with the same function.
            migrationBuilder.Sql("""
                CREATE TRIGGER activity_logs_no_truncate
                BEFORE TRUNCATE ON activity.activity_logs
                FOR EACH STATEMENT EXECUTE FUNCTION activity.reject_activity_log_change();
                """);

            migrationBuilder.CreateIndex(
                name: "ix_activity_logs_source",
                schema: "activity",
                table: "activity_logs",
                columns: new[] { "source_service", "activity_date_time" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ux_source_statuses_service",
                schema: "activity",
                table: "source_statuses",
                column: "service",
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER activity_logs_no_truncate ON activity.activity_logs;");

            migrationBuilder.DropTable(
                name: "source_statuses",
                schema: "activity");

            migrationBuilder.DropIndex(
                name: "ix_activity_logs_source",
                schema: "activity",
                table: "activity_logs");
        }
    }
}
