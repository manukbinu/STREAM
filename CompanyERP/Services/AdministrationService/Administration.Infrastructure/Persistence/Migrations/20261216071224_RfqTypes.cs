using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RfqTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "rfq_type_id",
                schema: "administration",
                table: "rfqs",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "rfq_types",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_rfq_types", x => x.id);
                    table.UniqueConstraint("ak_rfq_types_id_company_id", x => new { x.id, x.company_id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_rfqs_rfq_type_id_company_id",
                schema: "administration",
                table: "rfqs",
                columns: new[] { "rfq_type_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_types_company_id",
                schema: "administration",
                table: "rfq_types",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ux_rfq_types_company_code",
                schema: "administration",
                table: "rfq_types",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_rfq_types_company_name",
                schema: "administration",
                table: "rfq_types",
                columns: new[] { "company_id", "normalized_name" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.AddForeignKey(
                name: "fk_rfqs_rfq_types_rfq_type_id_company_id",
                schema: "administration",
                table: "rfqs",
                columns: new[] { "rfq_type_id", "company_id" },
                principalSchema: "administration",
                principalTable: "rfq_types",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_rfqs_rfq_types_rfq_type_id_company_id",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropTable(
                name: "rfq_types",
                schema: "administration");

            migrationBuilder.DropIndex(
                name: "ix_rfqs_rfq_type_id_company_id",
                schema: "administration",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "rfq_type_id",
                schema: "administration",
                table: "rfqs");
        }
    }
}
