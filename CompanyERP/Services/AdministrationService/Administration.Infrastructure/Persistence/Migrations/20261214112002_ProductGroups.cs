using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProductGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "product_groups",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    level = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    normalized_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    parent_id = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_groups", x => x.id);
                    table.UniqueConstraint("ak_product_groups_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_product_groups_level", "\"level\" IN ('Main', 'Sub', 'Product')");
                    table.CheckConstraint("ck_product_groups_parent", "(\"level\" = 'Main') = (parent_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_product_groups_product_groups_parent_id_company_id",
                        columns: x => new { x.parent_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "product_groups",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_product_groups_company_id",
                schema: "administration",
                table: "product_groups",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_groups_parent_id_company_id",
                schema: "administration",
                table: "product_groups",
                columns: new[] { "parent_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_product_groups_company_number",
                schema: "administration",
                table: "product_groups",
                columns: new[] { "company_id", "normalized_number" },
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "product_groups",
                schema: "administration");
        }
    }
}
