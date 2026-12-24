using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PriceComparisons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "price_comparisons",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rfq_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    latest_revision = table.Column<int>(type: "integer", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    changes = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_price_comparisons", x => x.id);
                    table.UniqueConstraint("ak_price_comparisons_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_price_comparisons_latest_revision", "latest_revision BETWEEN 0 AND 99");
                    table.CheckConstraint("ck_price_comparisons_status", "status IN ('Draft', 'Completed')");
                    table.ForeignKey(
                        name: "fk_price_comparisons_branches_branch_id_company_id",
                        columns: x => new { x.branch_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "branches",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_comparisons_rfqs_rfq_id_company_id",
                        columns: x => new { x.rfq_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfqs",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_comparison_revisions",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    comparison_id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    rates = table.Column<string>(type: "jsonb", nullable: false),
                    remarks = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_by = table.Column<long>(type: "bigint", nullable: true),
                    completed_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    suppliers = table.Column<string>(type: "jsonb", nullable: false),
                    notes = table.Column<string>(type: "jsonb", nullable: false),
                    item_count = table.Column<int>(type: "integer", nullable: true),
                    offered_count = table.Column<int>(type: "integer", nullable: true),
                    selected_total = table.Column<decimal>(type: "numeric(24,3)", nullable: true),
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
                    table.PrimaryKey("pk_price_comparison_revisions", x => x.id);
                    table.UniqueConstraint("ak_price_comparison_revisions_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_price_comparison_revisions_completed", "num_nonnulls(completed_at, completed_by, completed_by_name, item_count, offered_count, selected_total) IN (0, 6) AND (completed_at IS NULL OR currency IS NOT NULL)");
                    table.CheckConstraint("ck_price_comparison_revisions_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_price_comparison_revisions_notes_is_array", "jsonb_typeof(notes) = 'array'");
                    table.CheckConstraint("ck_price_comparison_revisions_number", "number BETWEEN 0 AND 99");
                    table.CheckConstraint("ck_price_comparison_revisions_rates_is_array", "jsonb_typeof(rates) = 'array'");
                    table.CheckConstraint("ck_price_comparison_revisions_suppliers_is_array", "jsonb_typeof(suppliers) = 'array'");
                    table.ForeignKey(
                        name: "fk_price_comparison_revisions_price_comparisons_comparison_id_",
                        columns: x => new { x.comparison_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "price_comparisons",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_comparison_lines",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    revision_id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    rfq_line_id = table.Column<long>(type: "bigint", nullable: true),
                    item_id = table.Column<long>(type: "bigint", nullable: true),
                    item_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    specification = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    manufacturer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    part_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    required_date = table.Column<DateOnly>(type: "date", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    unit_id = table.Column<long>(type: "bigint", nullable: true),
                    unit_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    choice = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    chosen_supplier_id = table.Column<long>(type: "bigint", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    outcome = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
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
                    table.PrimaryKey("pk_price_comparison_lines", x => x.id);
                    table.UniqueConstraint("ak_price_comparison_lines_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_price_comparison_lines_choice", "choice IN ('Lowest', 'Supplier', 'NotQuoted', 'LeftOut')");
                    table.CheckConstraint("ck_price_comparison_lines_chosen_supplier", "(choice = 'Supplier') = (chosen_supplier_id IS NOT NULL)");
                    table.CheckConstraint("ck_price_comparison_lines_number", "number >= 1");
                    table.CheckConstraint("ck_price_comparison_lines_outcome", "outcome IS NULL OR outcome IN ('Offered', 'NotQuoted', 'LeftOut')");
                    table.CheckConstraint("ck_price_comparison_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_price_comparison_lines_items_item_id_company_id",
                        columns: x => new { x.item_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "items",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_comparison_lines_price_comparison_revisions_revision_",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "price_comparison_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_comparison_lines_rfq_lines_rfq_line_id_company_id",
                        columns: x => new { x.rfq_line_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfq_lines",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_comparison_lines_suppliers_chosen_supplier_id_company",
                        columns: x => new { x.chosen_supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_comparison_lines_units_of_measure_unit_id_company_id",
                        columns: x => new { x.unit_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "units_of_measure",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_comparison_offers",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    line_id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    quotation_id = table.Column<long>(type: "bigint", nullable: false),
                    quotation_revision = table.Column<int>(type: "integer", nullable: false),
                    quotation_line_number = table.Column<int>(type: "integer", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    rate = table.Column<decimal>(type: "numeric(24,12)", nullable: true),
                    price = table.Column<decimal>(type: "numeric(24,6)", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,3)", nullable: true),
                    delivery_days = table.Column<int>(type: "integer", nullable: true),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    country_of_origin = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    offered_manufacturer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    offered_part_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    remarks = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    is_lowest = table.Column<bool>(type: "boolean", nullable: false),
                    is_selected = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_price_comparison_offers", x => x.id);
                    table.CheckConstraint("ck_price_comparison_offers_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_price_comparison_offers_notes_is_array", "jsonb_typeof(notes) = 'array'");
                    table.CheckConstraint("ck_price_comparison_offers_rate", "rate IS NULL OR rate > 0");
                    table.CheckConstraint("ck_price_comparison_offers_selected", "NOT is_selected OR (unit_price IS NOT NULL AND currency IS NOT NULL AND rate IS NOT NULL AND price IS NOT NULL AND amount IS NOT NULL)");
                    table.CheckConstraint("ck_price_comparison_offers_unit_price", "unit_price IS NULL OR unit_price >= 0");
                    table.CheckConstraint("ck_price_comparison_offers_version", "quotation_revision BETWEEN 0 AND 99 AND quotation_line_number >= 1");
                    table.ForeignKey(
                        name: "fk_price_comparison_offers_price_comparison_lines_line_id_comp",
                        columns: x => new { x.line_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "price_comparison_lines",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_comparison_offers_supplier_quotations_quotation_id_co",
                        columns: x => new { x.quotation_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "supplier_quotations",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_comparison_offers_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_lines_chosen_supplier_id_company_id",
                schema: "administration",
                table: "price_comparison_lines",
                columns: new[] { "chosen_supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_lines_company_id",
                schema: "administration",
                table: "price_comparison_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_lines_item_id_company_id",
                schema: "administration",
                table: "price_comparison_lines",
                columns: new[] { "item_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_lines_revision_id_company_id",
                schema: "administration",
                table: "price_comparison_lines",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_lines_rfq_line_id_company_id",
                schema: "administration",
                table: "price_comparison_lines",
                columns: new[] { "rfq_line_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_lines_unit_id_company_id",
                schema: "administration",
                table: "price_comparison_lines",
                columns: new[] { "unit_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_price_comparison_lines_revision_key",
                schema: "administration",
                table: "price_comparison_lines",
                columns: new[] { "revision_id", "key" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_price_comparison_lines_revision_number",
                schema: "administration",
                table: "price_comparison_lines",
                columns: new[] { "revision_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_offers_company_id",
                schema: "administration",
                table: "price_comparison_offers",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_offers_line_id_company_id",
                schema: "administration",
                table: "price_comparison_offers",
                columns: new[] { "line_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_offers_quotation_id_company_id",
                schema: "administration",
                table: "price_comparison_offers",
                columns: new[] { "quotation_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_offers_supplier_id_company_id",
                schema: "administration",
                table: "price_comparison_offers",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_price_comparison_offers_line_selected",
                schema: "administration",
                table: "price_comparison_offers",
                column: "line_id",
                unique: true,
                filter: "is_selected AND is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_price_comparison_offers_line_supplier",
                schema: "administration",
                table: "price_comparison_offers",
                columns: new[] { "line_id", "supplier_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_revisions_company_id",
                schema: "administration",
                table: "price_comparison_revisions",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_price_comparison_revisions_comparison_id_company_id",
                schema: "administration",
                table: "price_comparison_revisions",
                columns: new[] { "comparison_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_price_comparison_revisions_comparison_number",
                schema: "administration",
                table: "price_comparison_revisions",
                columns: new[] { "comparison_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_price_comparisons_branch_id_company_id",
                schema: "administration",
                table: "price_comparisons",
                columns: new[] { "branch_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_price_comparisons_company_id",
                schema: "administration",
                table: "price_comparisons",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_price_comparisons_rfq_id_company_id",
                schema: "administration",
                table: "price_comparisons",
                columns: new[] { "rfq_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_price_comparisons_company_number",
                schema: "administration",
                table: "price_comparisons",
                columns: new[] { "company_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_price_comparisons_rfq",
                schema: "administration",
                table: "price_comparisons",
                column: "rfq_id",
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "price_comparison_offers",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "price_comparison_lines",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "price_comparison_revisions",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "price_comparisons",
                schema: "administration");
        }
    }
}
