using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ManufacturerIdsAndApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_manufacturers_company_name",
                schema: "administration",
                table: "manufacturers");

            migrationBuilder.AddColumn<string>(
                name: "vendors_left_out",
                schema: "administration",
                table: "operations_settings",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                schema: "administration",
                table: "manufacturers",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "normalized_code",
                schema: "administration",
                table: "manufacturers",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "ak_item_suppliers_id_company_id",
                schema: "administration",
                table: "item_suppliers",
                columns: new[] { "id", "company_id" });

            migrationBuilder.CreateTable(
                name: "item_supplier_approvals",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    item_supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    manufacturer_id = table.Column<long>(type: "bigint", nullable: true),
                    remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("pk_item_supplier_approvals", x => x.id);
                    table.ForeignKey(
                        name: "fk_item_supplier_approvals_item_suppliers_item_supplier_id_com",
                        columns: x => new { x.item_supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "item_suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_item_supplier_approvals_manufacturers_manufacturer_id_compa",
                        columns: x => new { x.manufacturer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "manufacturers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_manufacturers_company_id_normalized_name",
                schema: "administration",
                table: "manufacturers",
                columns: new[] { "company_id", "normalized_name" });

            migrationBuilder.CreateIndex(
                name: "ux_manufacturers_company_code",
                schema: "administration",
                table: "manufacturers",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false AND normalized_code IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_manufacturers_company_name",
                schema: "administration",
                table: "manufacturers",
                columns: new[] { "company_id", "normalized_name" },
                unique: true,
                filter: "is_deleted = false AND normalized_code IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_item_supplier_approvals_company_id",
                schema: "administration",
                table: "item_supplier_approvals",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_supplier_approvals_item_supplier_id_company_id",
                schema: "administration",
                table: "item_supplier_approvals",
                columns: new[] { "item_supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_item_supplier_approvals_manufacturer",
                schema: "administration",
                table: "item_supplier_approvals",
                column: "manufacturer_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_supplier_approvals_manufacturer_id_company_id",
                schema: "administration",
                table: "item_supplier_approvals",
                columns: new[] { "manufacturer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_item_supplier_approvals_link_local",
                schema: "administration",
                table: "item_supplier_approvals",
                column: "item_supplier_id",
                unique: true,
                filter: "is_deleted = false AND manufacturer_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_item_supplier_approvals_link_manufacturer",
                schema: "administration",
                table: "item_supplier_approvals",
                columns: new[] { "item_supplier_id", "manufacturer_id" },
                unique: true,
                filter: "is_deleted = false AND manufacturer_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "item_supplier_approvals",
                schema: "administration");

            migrationBuilder.DropIndex(
                name: "ix_manufacturers_company_id_normalized_name",
                schema: "administration",
                table: "manufacturers");

            migrationBuilder.DropIndex(
                name: "ux_manufacturers_company_code",
                schema: "administration",
                table: "manufacturers");

            migrationBuilder.DropIndex(
                name: "ux_manufacturers_company_name",
                schema: "administration",
                table: "manufacturers");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_item_suppliers_id_company_id",
                schema: "administration",
                table: "item_suppliers");

            migrationBuilder.DropColumn(
                name: "vendors_left_out",
                schema: "administration",
                table: "operations_settings");

            migrationBuilder.DropColumn(
                name: "code",
                schema: "administration",
                table: "manufacturers");

            migrationBuilder.DropColumn(
                name: "normalized_code",
                schema: "administration",
                table: "manufacturers");

            migrationBuilder.CreateIndex(
                name: "ux_manufacturers_company_name",
                schema: "administration",
                table: "manufacturers",
                columns: new[] { "company_id", "normalized_name" },
                unique: true,
                filter: "is_deleted = false");
        }
    }
}
