using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RfqEnquiries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "enquiry_body",
                schema: "administration",
                table: "rfqs",
                type: "character varying(10000)",
                maxLength: 10000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "enquiry_subject",
                schema: "administration",
                table: "rfqs",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "reply_by",
                schema: "administration",
                table: "rfqs",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "enquiry_body",
                schema: "administration",
                table: "rfq_settings",
                type: "character varying(10000)",
                maxLength: 10000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "enquiry_subject",
                schema: "administration",
                table: "rfq_settings",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "ak_rfq_lines_id_company_id",
                schema: "administration",
                table: "rfq_lines",
                columns: new[] { "id", "company_id" });

            migrationBuilder.CreateTable(
                name: "rfq_enquiries",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    rfq_id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    body = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_by = table.Column<long>(type: "bigint", nullable: true),
                    sent_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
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
                    table.PrimaryKey("pk_rfq_enquiries", x => x.id);
                    table.UniqueConstraint("ak_rfq_enquiries_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_rfq_enquiries_attempts", "attempts >= 0");
                    table.CheckConstraint("ck_rfq_enquiries_sent", "(status = 'Sent') = (sent_at IS NOT NULL)");
                    table.CheckConstraint("ck_rfq_enquiries_status", "status IN ('NotSent', 'Sending', 'Sent', 'Failed')");
                    table.ForeignKey(
                        name: "fk_rfq_enquiries_rfqs_rfq_id_company_id",
                        columns: x => new { x.rfq_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfqs",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfq_enquiries_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfq_enquiry_files",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    enquiry_id = table.Column<long>(type: "bigint", nullable: false),
                    file_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    checksum = table.Column<string>(type: "character(64)", nullable: false),
                    storage_name = table.Column<string>(type: "character(32)", nullable: false),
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
                    table.PrimaryKey("pk_rfq_enquiry_files", x => x.id);
                    table.CheckConstraint("ck_rfq_enquiry_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_rfq_enquiry_files_size", "size_bytes > 0");
                    table.CheckConstraint("ck_rfq_enquiry_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
                    table.ForeignKey(
                        name: "fk_rfq_enquiry_files_rfq_enquiries_enquiry_id_company_id",
                        columns: x => new { x.enquiry_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfq_enquiries",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfq_enquiry_lines",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    enquiry_id = table.Column<long>(type: "bigint", nullable: false),
                    rfq_line_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_rfq_enquiry_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_rfq_enquiry_lines_rfq_enquiries_enquiry_id_company_id",
                        columns: x => new { x.enquiry_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfq_enquiries",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfq_enquiry_lines_rfq_lines_rfq_line_id_company_id",
                        columns: x => new { x.rfq_line_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfq_lines",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiries_company_id",
                schema: "administration",
                table: "rfq_enquiries",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiries_rfq_id_company_id",
                schema: "administration",
                table: "rfq_enquiries",
                columns: new[] { "rfq_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiries_supplier",
                schema: "administration",
                table: "rfq_enquiries",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiries_supplier_id_company_id",
                schema: "administration",
                table: "rfq_enquiries",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_rfq_enquiries_rfq_supplier",
                schema: "administration",
                table: "rfq_enquiries",
                columns: new[] { "rfq_id", "supplier_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiry_files_company_id",
                schema: "administration",
                table: "rfq_enquiry_files",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiry_files_enquiry",
                schema: "administration",
                table: "rfq_enquiry_files",
                column: "enquiry_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiry_files_enquiry_id_company_id",
                schema: "administration",
                table: "rfq_enquiry_files",
                columns: new[] { "enquiry_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiry_lines_company_id",
                schema: "administration",
                table: "rfq_enquiry_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiry_lines_enquiry_id_company_id",
                schema: "administration",
                table: "rfq_enquiry_lines",
                columns: new[] { "enquiry_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiry_lines_rfq_line",
                schema: "administration",
                table: "rfq_enquiry_lines",
                column: "rfq_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_enquiry_lines_rfq_line_id_company_id",
                schema: "administration",
                table: "rfq_enquiry_lines",
                columns: new[] { "rfq_line_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_rfq_enquiry_lines_enquiry_line",
                schema: "administration",
                table: "rfq_enquiry_lines",
                columns: new[] { "enquiry_id", "rfq_line_id" },
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rfq_enquiry_files",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "rfq_enquiry_lines",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "rfq_enquiries",
                schema: "administration");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_rfq_lines_id_company_id",
                schema: "administration",
                table: "rfq_lines");

            migrationBuilder.DropColumn(
                name: "enquiry_body",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "enquiry_subject",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "reply_by",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "enquiry_body",
                schema: "administration",
                table: "rfq_settings");

            migrationBuilder.DropColumn(
                name: "enquiry_subject",
                schema: "administration",
                table: "rfq_settings");
        }
    }
}
