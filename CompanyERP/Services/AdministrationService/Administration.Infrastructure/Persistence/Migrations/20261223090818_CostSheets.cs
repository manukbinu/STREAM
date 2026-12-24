using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CostSheets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "cost_sheet_approver_role_id",
                schema: "administration",
                table: "rfq_settings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cost_sheet_approver_role_name",
                schema: "administration",
                table: "rfq_settings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "charge_types",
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
                    table.PrimaryKey("pk_charge_types", x => x.id);
                    table.UniqueConstraint("ak_charge_types_id_company_id", x => new { x.id, x.company_id });
                });

            migrationBuilder.CreateTable(
                name: "cost_sheets",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rfq_id = table.Column<long>(type: "bigint", nullable: false),
                    comparison_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    latest_revision = table.Column<int>(type: "integer", nullable: false),
                    approver_role_id = table.Column<long>(type: "bigint", nullable: true),
                    approver_role_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    return_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status_changed_by = table.Column<long>(type: "bigint", nullable: true),
                    status_changed_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("pk_cost_sheets", x => x.id);
                    table.UniqueConstraint("ak_cost_sheets_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_cost_sheets_approver", "status = 'Draft' OR (approver_role_id IS NOT NULL AND approver_role_name IS NOT NULL)");
                    table.CheckConstraint("ck_cost_sheets_latest_revision", "latest_revision BETWEEN 0 AND 99");
                    table.CheckConstraint("ck_cost_sheets_return_reason", "status <> 'Returned' OR return_reason IS NOT NULL");
                    table.CheckConstraint("ck_cost_sheets_status", "status IN ('Draft', 'Submitted', 'Returned', 'Approved')");
                    table.ForeignKey(
                        name: "fk_cost_sheets_branches_branch_id_company_id",
                        columns: x => new { x.branch_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "branches",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cost_sheets_price_comparisons_comparison_id_company_id",
                        columns: x => new { x.comparison_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "price_comparisons",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cost_sheets_rfqs_rfq_id_company_id",
                        columns: x => new { x.rfq_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfqs",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cost_sheet_revisions",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    cost_sheet_id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    profit_percent = table.Column<decimal>(type: "numeric(7,3)", nullable: true),
                    item_profits = table.Column<string>(type: "jsonb", nullable: false),
                    rates = table.Column<string>(type: "jsonb", nullable: false),
                    remarks = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    submitted_by = table.Column<long>(type: "bigint", nullable: true),
                    submitted_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    item_count = table.Column<int>(type: "integer", nullable: true),
                    offered_count = table.Column<int>(type: "integer", nullable: true),
                    cost_total = table.Column<decimal>(type: "numeric(24,3)", nullable: true),
                    charges_total = table.Column<decimal>(type: "numeric(24,3)", nullable: true),
                    profit_total = table.Column<decimal>(type: "numeric(24,3)", nullable: true),
                    total = table.Column<decimal>(type: "numeric(24,3)", nullable: true),
                    notes = table.Column<string>(type: "jsonb", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by = table.Column<long>(type: "bigint", nullable: true),
                    approved_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("pk_cost_sheet_revisions", x => x.id);
                    table.UniqueConstraint("ak_cost_sheet_revisions_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_cost_sheet_revisions_approved", "num_nonnulls(approved_at, approved_by, approved_by_name) IN (0, 3) AND (approved_at IS NULL OR submitted_at IS NOT NULL)");
                    table.CheckConstraint("ck_cost_sheet_revisions_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_cost_sheet_revisions_item_profits_is_array", "jsonb_typeof(item_profits) = 'array'");
                    table.CheckConstraint("ck_cost_sheet_revisions_notes_is_array", "jsonb_typeof(notes) = 'array'");
                    table.CheckConstraint("ck_cost_sheet_revisions_number", "number BETWEEN 0 AND 99");
                    table.CheckConstraint("ck_cost_sheet_revisions_profit_percent", "profit_percent IS NULL OR profit_percent BETWEEN 0 AND 1000");
                    table.CheckConstraint("ck_cost_sheet_revisions_rates_is_array", "jsonb_typeof(rates) = 'array'");
                    table.CheckConstraint("ck_cost_sheet_revisions_submitted", "num_nonnulls(submitted_at, submitted_by, submitted_by_name, item_count, offered_count, cost_total, charges_total, profit_total, total) IN (0, 9) AND (submitted_at IS NULL OR (currency IS NOT NULL AND profit_percent IS NOT NULL))");
                    table.CheckConstraint("ck_cost_sheet_revisions_total", "total IS NULL OR cost_total + charges_total + profit_total = total");
                    table.ForeignKey(
                        name: "fk_cost_sheet_revisions_cost_sheets_cost_sheet_id_company_id",
                        columns: x => new { x.cost_sheet_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "cost_sheets",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cost_sheet_charges",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    revision_id = table.Column<long>(type: "bigint", nullable: false),
                    item_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    position = table.Column<int>(type: "integer", nullable: false),
                    charge_type_id = table.Column<long>(type: "bigint", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    basis = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    value = table.Column<decimal>(type: "numeric(19,4)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    type_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    rate = table.Column<decimal>(type: "numeric(24,12)", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,3)", nullable: true),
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
                    table.PrimaryKey("pk_cost_sheet_charges", x => x.id);
                    table.CheckConstraint("ck_cost_sheet_charges_basis", "basis IN ('Amount', 'Percentage')");
                    table.CheckConstraint("ck_cost_sheet_charges_currency", "(basis = 'Amount') = (currency IS NOT NULL) AND (currency IS NULL OR currency ~ '^[A-Z]{3}$')");
                    table.CheckConstraint("ck_cost_sheet_charges_position", "position >= 1");
                    table.CheckConstraint("ck_cost_sheet_charges_settled", "(rate IS NULL OR rate > 0) AND (amount IS NULL OR (amount >= 0 AND type_name IS NOT NULL))");
                    table.CheckConstraint("ck_cost_sheet_charges_value", "value >= 0 AND (basis = 'Amount' OR value <= 1000)");
                    table.ForeignKey(
                        name: "fk_cost_sheet_charges_charge_types_charge_type_id_company_id",
                        columns: x => new { x.charge_type_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "charge_types",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cost_sheet_charges_cost_sheet_revisions_revision_id_company",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "cost_sheet_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cost_sheet_lines",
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
                    outcome = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: true),
                    unit_cost = table.Column<decimal>(type: "numeric(24,6)", nullable: true),
                    not_lowest = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    delivery_days = table.Column<int>(type: "integer", nullable: true),
                    cost = table.Column<decimal>(type: "numeric(18,3)", nullable: true),
                    own_charges = table.Column<decimal>(type: "numeric(18,3)", nullable: true),
                    shared_charges = table.Column<decimal>(type: "numeric(18,3)", nullable: true),
                    profit_percent = table.Column<decimal>(type: "numeric(7,3)", nullable: true),
                    profit = table.Column<decimal>(type: "numeric(18,3)", nullable: true),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,3)", nullable: true),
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
                    table.PrimaryKey("pk_cost_sheet_lines", x => x.id);
                    table.CheckConstraint("ck_cost_sheet_lines_adds_up", "amount IS NULL OR (cost + own_charges + shared_charges + profit = amount AND cost >= 0 AND own_charges >= 0 AND shared_charges >= 0 AND profit >= 0)");
                    table.CheckConstraint("ck_cost_sheet_lines_number", "number >= 1");
                    table.CheckConstraint("ck_cost_sheet_lines_outcome", "outcome IN ('Offered', 'NotQuoted')");
                    table.CheckConstraint("ck_cost_sheet_lines_price", "num_nonnulls(supplier_id, unit_cost, cost, own_charges, shared_charges, profit_percent, profit, unit_price, amount) = CASE WHEN outcome = 'Offered' THEN 9 ELSE 0 END");
                    table.CheckConstraint("ck_cost_sheet_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_cost_sheet_lines_cost_sheet_revisions_revision_id_company_id",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "cost_sheet_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cost_sheet_lines_items_item_id_company_id",
                        columns: x => new { x.item_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "items",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cost_sheet_lines_rfq_lines_rfq_line_id_company_id",
                        columns: x => new { x.rfq_line_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfq_lines",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cost_sheet_lines_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cost_sheet_lines_units_of_measure_unit_id_company_id",
                        columns: x => new { x.unit_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "units_of_measure",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_charge_types_company_id",
                schema: "administration",
                table: "charge_types",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ux_charge_types_company_code",
                schema: "administration",
                table: "charge_types",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_charge_types_company_name",
                schema: "administration",
                table: "charge_types",
                columns: new[] { "company_id", "normalized_name" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_charges_charge_type_id_company_id",
                schema: "administration",
                table: "cost_sheet_charges",
                columns: new[] { "charge_type_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_charges_company_id",
                schema: "administration",
                table: "cost_sheet_charges",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_charges_revision_id_company_id",
                schema: "administration",
                table: "cost_sheet_charges",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_cost_sheet_charges_revision_item_position",
                schema: "administration",
                table: "cost_sheet_charges",
                columns: new[] { "revision_id", "item_key", "position" },
                unique: true,
                filter: "is_deleted = false")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_lines_company_id",
                schema: "administration",
                table: "cost_sheet_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_lines_item_id_company_id",
                schema: "administration",
                table: "cost_sheet_lines",
                columns: new[] { "item_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_lines_revision_id_company_id",
                schema: "administration",
                table: "cost_sheet_lines",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_lines_rfq_line_id_company_id",
                schema: "administration",
                table: "cost_sheet_lines",
                columns: new[] { "rfq_line_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_lines_supplier_id_company_id",
                schema: "administration",
                table: "cost_sheet_lines",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_lines_unit_id_company_id",
                schema: "administration",
                table: "cost_sheet_lines",
                columns: new[] { "unit_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_cost_sheet_lines_revision_key",
                schema: "administration",
                table: "cost_sheet_lines",
                columns: new[] { "revision_id", "key" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_cost_sheet_lines_revision_number",
                schema: "administration",
                table: "cost_sheet_lines",
                columns: new[] { "revision_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_revisions_company_id",
                schema: "administration",
                table: "cost_sheet_revisions",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheet_revisions_cost_sheet_id_company_id",
                schema: "administration",
                table: "cost_sheet_revisions",
                columns: new[] { "cost_sheet_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_cost_sheet_revisions_cost_sheet_number",
                schema: "administration",
                table: "cost_sheet_revisions",
                columns: new[] { "cost_sheet_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheets_branch_id_company_id",
                schema: "administration",
                table: "cost_sheets",
                columns: new[] { "branch_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheets_company_id",
                schema: "administration",
                table: "cost_sheets",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheets_comparison_id_company_id",
                schema: "administration",
                table: "cost_sheets",
                columns: new[] { "comparison_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_sheets_rfq_id_company_id",
                schema: "administration",
                table: "cost_sheets",
                columns: new[] { "rfq_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_cost_sheets_company_number",
                schema: "administration",
                table: "cost_sheets",
                columns: new[] { "company_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_cost_sheets_rfq",
                schema: "administration",
                table: "cost_sheets",
                column: "rfq_id",
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cost_sheet_charges",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "cost_sheet_lines",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "charge_types",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "cost_sheet_revisions",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "cost_sheets",
                schema: "administration");

            migrationBuilder.DropColumn(
                name: "cost_sheet_approver_role_id",
                schema: "administration",
                table: "rfq_settings");

            migrationBuilder.DropColumn(
                name: "cost_sheet_approver_role_name",
                schema: "administration",
                table: "rfq_settings");
        }
    }
}
