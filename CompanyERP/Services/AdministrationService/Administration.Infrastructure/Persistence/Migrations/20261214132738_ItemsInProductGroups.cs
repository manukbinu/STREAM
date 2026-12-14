using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemsInProductGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_items_item_categories_category_id_company_id",
                schema: "administration",
                table: "items");

            migrationBuilder.DropTable(
                name: "supplier_item_categories",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "item_categories",
                schema: "administration");

            // An item's category is not carried over to its group: they are different lists, and a category's id means nothing among the groups. The categories were temporary data, so the
            // column is dropped and the new one starts empty, whatever the old one held.
            migrationBuilder.DropIndex(
                name: "ix_items_category_id_company_id",
                schema: "administration",
                table: "items");

            migrationBuilder.DropColumn(
                name: "category_id",
                schema: "administration",
                table: "items");

            migrationBuilder.AddColumn<long>(
                name: "product_group_id",
                schema: "administration",
                table: "items",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_items_product_group_id_company_id",
                schema: "administration",
                table: "items",
                columns: new[] { "product_group_id", "company_id" });

            migrationBuilder.CreateTable(
                name: "supplier_product_groups",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    product_group_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_supplier_product_groups", x => x.id);
                    table.ForeignKey(
                        name: "fk_supplier_product_groups_product_groups_product_group_id_com",
                        columns: x => new { x.product_group_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "product_groups",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_product_groups_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_product_groups_company_id",
                schema: "administration",
                table: "supplier_product_groups",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_product_groups_group",
                schema: "administration",
                table: "supplier_product_groups",
                column: "product_group_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_product_groups_product_group_id_company_id",
                schema: "administration",
                table: "supplier_product_groups",
                columns: new[] { "product_group_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_product_groups_supplier_id_company_id",
                schema: "administration",
                table: "supplier_product_groups",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_product_groups_supplier_group",
                schema: "administration",
                table: "supplier_product_groups",
                columns: new[] { "supplier_id", "product_group_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.AddForeignKey(
                name: "fk_items_product_groups_product_group_id_company_id",
                schema: "administration",
                table: "items",
                columns: new[] { "product_group_id", "company_id" },
                principalSchema: "administration",
                principalTable: "product_groups",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_items_product_groups_product_group_id_company_id",
                schema: "administration",
                table: "items");

            migrationBuilder.DropTable(
                name: "supplier_product_groups",
                schema: "administration");

            migrationBuilder.DropIndex(
                name: "ix_items_product_group_id_company_id",
                schema: "administration",
                table: "items");

            migrationBuilder.DropColumn(
                name: "product_group_id",
                schema: "administration",
                table: "items");

            migrationBuilder.AddColumn<long>(
                name: "category_id",
                schema: "administration",
                table: "items",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_items_category_id_company_id",
                schema: "administration",
                table: "items",
                columns: new[] { "category_id", "company_id" });

            migrationBuilder.CreateTable(
                name: "item_categories",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_item_categories", x => x.id);
                    table.UniqueConstraint("ak_item_categories_id_company_id", x => new { x.id, x.company_id });
                });

            migrationBuilder.CreateTable(
                name: "supplier_item_categories",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    company_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    item_category_id = table.Column<long>(type: "bigint", nullable: false),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_item_categories", x => x.id);
                    table.ForeignKey(
                        name: "fk_supplier_item_categories_item_categories_item_category_id_c",
                        columns: x => new { x.item_category_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "item_categories",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_item_categories_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_item_categories_company_id",
                schema: "administration",
                table: "item_categories",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ux_item_categories_company_name",
                schema: "administration",
                table: "item_categories",
                columns: new[] { "company_id", "normalized_name" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_item_categories_category",
                schema: "administration",
                table: "supplier_item_categories",
                column: "item_category_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_item_categories_company_id",
                schema: "administration",
                table: "supplier_item_categories",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_item_categories_item_category_id_company_id",
                schema: "administration",
                table: "supplier_item_categories",
                columns: new[] { "item_category_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_item_categories_supplier_id_company_id",
                schema: "administration",
                table: "supplier_item_categories",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_item_categories_supplier_category",
                schema: "administration",
                table: "supplier_item_categories",
                columns: new[] { "supplier_id", "item_category_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.AddForeignKey(
                name: "fk_items_item_categories_category_id_company_id",
                schema: "administration",
                table: "items",
                columns: new[] { "category_id", "company_id" },
                principalSchema: "administration",
                principalTable: "item_categories",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
