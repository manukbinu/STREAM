using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Procurement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "item_categories",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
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
                    table.PrimaryKey("pk_item_categories", x => x.id);
                    table.UniqueConstraint("ak_item_categories_id_company_id", x => new { x.id, x.company_id });
                });

            migrationBuilder.CreateTable(
                name: "manufacturers",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    country_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_manufacturers", x => x.id);
                    table.UniqueConstraint("ak_manufacturers_id_company_id", x => new { x.id, x.company_id });
                });

            migrationBuilder.CreateTable(
                name: "units_of_measure",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_units_of_measure", x => x.id);
                    table.UniqueConstraint("ak_units_of_measure_id_company_id", x => new { x.id, x.company_id });
                });

            migrationBuilder.CreateTable(
                name: "supplier_item_categories",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    item_category_id = table.Column<long>(type: "bigint", nullable: false),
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

            migrationBuilder.CreateTable(
                name: "manufacturer_aliases",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    manufacturer_id = table.Column<long>(type: "bigint", nullable: false),
                    alias = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    normalized_alias = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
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
                    table.PrimaryKey("pk_manufacturer_aliases", x => x.id);
                    table.ForeignKey(
                        name: "fk_manufacturer_aliases_manufacturers_manufacturer_id_company_",
                        columns: x => new { x.manufacturer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "manufacturers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_manufacturers",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    manufacturer_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_supplier_manufacturers", x => x.id);
                    table.ForeignKey(
                        name: "fk_supplier_manufacturers_manufacturers_manufacturer_id_compan",
                        columns: x => new { x.manufacturer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "manufacturers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_manufacturers_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "items",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    specification = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    category_id = table.Column<long>(type: "bigint", nullable: true),
                    unit_id = table.Column<long>(type: "bigint", nullable: true),
                    manufacturer_id = table.Column<long>(type: "bigint", nullable: true),
                    manufacturer_part_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_items", x => x.id);
                    table.UniqueConstraint("ak_items_id_company_id", x => new { x.id, x.company_id });
                    table.ForeignKey(
                        name: "fk_items_item_categories_category_id_company_id",
                        columns: x => new { x.category_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "item_categories",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_manufacturers_manufacturer_id_company_id",
                        columns: x => new { x.manufacturer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "manufacturers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_units_of_measure_unit_id_company_id",
                        columns: x => new { x.unit_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "units_of_measure",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "unit_aliases",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    unit_of_measure_id = table.Column<long>(type: "bigint", nullable: false),
                    alias = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    normalized_alias = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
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
                    table.PrimaryKey("pk_unit_aliases", x => x.id);
                    table.ForeignKey(
                        name: "fk_unit_aliases_units_of_measure_unit_of_measure_id_company_id",
                        columns: x => new { x.unit_of_measure_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "units_of_measure",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "item_customer_codes",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    item_id = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<long>(type: "bigint", nullable: false),
                    material_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    normalized_material_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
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
                    table.PrimaryKey("pk_item_customer_codes", x => x.id);
                    table.ForeignKey(
                        name: "fk_item_customer_codes_customers_customer_id_company_id",
                        columns: x => new { x.customer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "customers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_item_customer_codes_items_item_id_company_id",
                        columns: x => new { x.item_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "items",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "item_suppliers",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    item_id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_item_suppliers", x => x.id);
                    table.ForeignKey(
                        name: "fk_item_suppliers_items_item_id_company_id",
                        columns: x => new { x.item_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "items",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_item_suppliers_suppliers_supplier_id_company_id",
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
                name: "ix_item_customer_codes_company_id",
                schema: "administration",
                table: "item_customer_codes",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_customer_codes_customer_id_company_id",
                schema: "administration",
                table: "item_customer_codes",
                columns: new[] { "customer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_item_customer_codes_customer_number",
                schema: "administration",
                table: "item_customer_codes",
                columns: new[] { "company_id", "customer_id", "normalized_material_number" });

            migrationBuilder.CreateIndex(
                name: "ix_item_customer_codes_item_id_company_id",
                schema: "administration",
                table: "item_customer_codes",
                columns: new[] { "item_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_item_customer_codes_item_customer_number",
                schema: "administration",
                table: "item_customer_codes",
                columns: new[] { "item_id", "customer_id", "normalized_material_number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_item_suppliers_company_id",
                schema: "administration",
                table: "item_suppliers",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_suppliers_item_id_company_id",
                schema: "administration",
                table: "item_suppliers",
                columns: new[] { "item_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_item_suppliers_supplier",
                schema: "administration",
                table: "item_suppliers",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_suppliers_supplier_id_company_id",
                schema: "administration",
                table: "item_suppliers",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_item_suppliers_item_supplier",
                schema: "administration",
                table: "item_suppliers",
                columns: new[] { "item_id", "supplier_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_items_category_id_company_id",
                schema: "administration",
                table: "items",
                columns: new[] { "category_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_items_company_id",
                schema: "administration",
                table: "items",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_company_manufacturer",
                schema: "administration",
                table: "items",
                columns: new[] { "company_id", "manufacturer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_items_manufacturer_id_company_id",
                schema: "administration",
                table: "items",
                columns: new[] { "manufacturer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_items_unit_id_company_id",
                schema: "administration",
                table: "items",
                columns: new[] { "unit_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_items_company_code",
                schema: "administration",
                table: "items",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_manufacturer_aliases_company_alias",
                schema: "administration",
                table: "manufacturer_aliases",
                columns: new[] { "company_id", "normalized_alias" });

            migrationBuilder.CreateIndex(
                name: "ix_manufacturer_aliases_company_id",
                schema: "administration",
                table: "manufacturer_aliases",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_manufacturer_aliases_manufacturer_id_company_id",
                schema: "administration",
                table: "manufacturer_aliases",
                columns: new[] { "manufacturer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_manufacturer_aliases_manufacturer_alias",
                schema: "administration",
                table: "manufacturer_aliases",
                columns: new[] { "manufacturer_id", "normalized_alias" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_manufacturers_company_id",
                schema: "administration",
                table: "manufacturers",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ux_manufacturers_company_name",
                schema: "administration",
                table: "manufacturers",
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

            migrationBuilder.CreateIndex(
                name: "ix_supplier_manufacturers_company_id",
                schema: "administration",
                table: "supplier_manufacturers",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_manufacturers_manufacturer",
                schema: "administration",
                table: "supplier_manufacturers",
                column: "manufacturer_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_manufacturers_manufacturer_id_company_id",
                schema: "administration",
                table: "supplier_manufacturers",
                columns: new[] { "manufacturer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_manufacturers_supplier_id_company_id",
                schema: "administration",
                table: "supplier_manufacturers",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_manufacturers_supplier_manufacturer",
                schema: "administration",
                table: "supplier_manufacturers",
                columns: new[] { "supplier_id", "manufacturer_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_unit_aliases_company_alias",
                schema: "administration",
                table: "unit_aliases",
                columns: new[] { "company_id", "normalized_alias" });

            migrationBuilder.CreateIndex(
                name: "ix_unit_aliases_company_id",
                schema: "administration",
                table: "unit_aliases",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_unit_aliases_unit_of_measure_id_company_id",
                schema: "administration",
                table: "unit_aliases",
                columns: new[] { "unit_of_measure_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_unit_aliases_unit_alias",
                schema: "administration",
                table: "unit_aliases",
                columns: new[] { "unit_of_measure_id", "normalized_alias" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_units_of_measure_company_id",
                schema: "administration",
                table: "units_of_measure",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ux_units_of_measure_company_code",
                schema: "administration",
                table: "units_of_measure",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_units_of_measure_company_name",
                schema: "administration",
                table: "units_of_measure",
                columns: new[] { "company_id", "normalized_name" },
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "item_customer_codes",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "item_suppliers",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "manufacturer_aliases",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_item_categories",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_manufacturers",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "unit_aliases",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "items",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "item_categories",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "manufacturers",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "units_of_measure",
                schema: "administration");
        }
    }
}
