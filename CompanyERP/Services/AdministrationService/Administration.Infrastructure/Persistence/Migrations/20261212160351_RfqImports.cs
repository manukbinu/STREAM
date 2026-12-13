using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RfqImports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rfq_imports",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    rfq_id = table.Column<long>(type: "bigint", nullable: true),
                    customer_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reader = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    file_ids = table.Column<string>(type: "jsonb", nullable: false),
                    warnings = table.Column<string>(type: "jsonb", nullable: false),
                    needs_check = table.Column<bool>(type: "boolean", nullable: false),
                    checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    checked_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    error_message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    branch_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfq_imports", x => x.id);
                    table.CheckConstraint("ck_rfq_imports_file_ids_is_array", "jsonb_typeof(file_ids) = 'array'");
                    table.CheckConstraint("ck_rfq_imports_status", "status IN ('Reading', 'Ready', 'Unreadable', 'Failed')");
                    table.CheckConstraint("ck_rfq_imports_warnings_is_array", "jsonb_typeof(warnings) = 'array'");
                    table.ForeignKey(
                        name: "fk_rfq_imports_branches_branch_id_company_id",
                        columns: x => new { x.branch_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "branches",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfq_imports_customers_customer_id_company_id",
                        columns: x => new { x.customer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "customers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfq_imports_rfqs_rfq_id_company_id",
                        columns: x => new { x.rfq_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfqs",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_imports_branch_id_company_id",
                schema: "administration",
                table: "rfq_imports",
                columns: new[] { "branch_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_imports_company_id",
                schema: "administration",
                table: "rfq_imports",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_imports_company_rfq",
                schema: "administration",
                table: "rfq_imports",
                columns: new[] { "company_id", "rfq_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_imports_customer_id_company_id",
                schema: "administration",
                table: "rfq_imports",
                columns: new[] { "customer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_imports_rfq_id_company_id",
                schema: "administration",
                table: "rfq_imports",
                columns: new[] { "rfq_id", "company_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rfq_imports",
                schema: "administration");
        }
    }
}
