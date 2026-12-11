using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Suppliers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "suppliers_branch_wise",
                schema: "administration",
                table: "operations_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "suppliers",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    inactive_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    active_from = table.Column<DateOnly>(type: "date", nullable: false),
                    tax_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    trade_licence_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    country_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    emirate_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    payment_schedule_id = table.Column<long>(type: "bigint", nullable: true),
                    location = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    po_box = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    mobile = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    website = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    fax = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    picture_file_id = table.Column<long>(type: "bigint", nullable: true),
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
                    branch_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suppliers", x => x.id);
                    table.UniqueConstraint("ak_suppliers_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_suppliers_emirate", "emirate_code IS NULL OR country_code IS NOT DISTINCT FROM 'AE'");
                    table.CheckConstraint("ck_suppliers_inactive_reason", "is_active OR inactive_reason IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_suppliers_branches_branch_id_company_id",
                        columns: x => new { x.branch_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "branches",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_suppliers_payment_schedules_payment_schedule_id_company_id",
                        columns: x => new { x.payment_schedule_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "payment_schedules",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_bank_accounts",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    account_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    account_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                    bank_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    bank_branch = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    swift_code = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    currency_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    country_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    emirate_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    bank_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_supplier_bank_accounts", x => x.id);
                    table.CheckConstraint("ck_supplier_bank_accounts_emirate", "emirate_code IS NULL OR country_code IS NOT DISTINCT FROM 'AE'");
                    table.CheckConstraint("ck_supplier_bank_accounts_number", "account_number IS NOT NULL OR iban IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_supplier_bank_accounts_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_contacts",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    designation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_supplier_contacts", x => x.id);
                    table.ForeignKey(
                        name: "fk_supplier_contacts_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_files",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: true),
                    purpose = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    file_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    storage_name = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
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
                    table.PrimaryKey("pk_supplier_files", x => x.id);
                    table.UniqueConstraint("ak_supplier_files_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_supplier_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_supplier_files_purpose", "purpose IN ('picture', 'document')");
                    table.CheckConstraint("ck_supplier_files_size", "size_bytes > 0");
                    table.CheckConstraint("ck_supplier_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
                    table.ForeignKey(
                        name: "fk_supplier_files_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_terms",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    terms_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_supplier_terms", x => x.id);
                    table.ForeignKey(
                        name: "fk_supplier_terms_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_terms_terms_and_conditions_terms_id_company_id",
                        columns: x => new { x.terms_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "terms_and_conditions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_documents",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: false),
                    document_type_id = table.Column<long>(type: "bigint", nullable: false),
                    expiry_date = table.Column<DateOnly>(type: "date", nullable: true),
                    file_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_supplier_documents", x => x.id);
                    table.ForeignKey(
                        name: "fk_supplier_documents_document_types_document_type_id_company_",
                        columns: x => new { x.document_type_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "document_types",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_documents_supplier_files_file_id_company_id",
                        columns: x => new { x.file_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "supplier_files",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_documents_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_bank_accounts_company_id",
                schema: "administration",
                table: "supplier_bank_accounts",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_bank_accounts_supplier_id_company_id",
                schema: "administration",
                table: "supplier_bank_accounts",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_contacts_company_id",
                schema: "administration",
                table: "supplier_contacts",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_contacts_supplier_id_company_id",
                schema: "administration",
                table: "supplier_contacts",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_documents_company_id",
                schema: "administration",
                table: "supplier_documents",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_documents_document_type_id_company_id",
                schema: "administration",
                table: "supplier_documents",
                columns: new[] { "document_type_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_documents_file_id_company_id",
                schema: "administration",
                table: "supplier_documents",
                columns: new[] { "file_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_documents_supplier_id_company_id",
                schema: "administration",
                table: "supplier_documents",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_files_company_id",
                schema: "administration",
                table: "supplier_files",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_files_supplier_id_company_id",
                schema: "administration",
                table: "supplier_files",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_files_storage_name",
                schema: "administration",
                table: "supplier_files",
                column: "storage_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_supplier_terms_company_id",
                schema: "administration",
                table: "supplier_terms",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_terms_supplier_id_company_id",
                schema: "administration",
                table: "supplier_terms",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_terms_terms_id_company_id",
                schema: "administration",
                table: "supplier_terms",
                columns: new[] { "terms_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_terms_supplier_id_terms_id",
                schema: "administration",
                table: "supplier_terms",
                columns: new[] { "supplier_id", "terms_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_branch_id_company_id",
                schema: "administration",
                table: "suppliers",
                columns: new[] { "branch_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_company_id",
                schema: "administration",
                table: "suppliers",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_payment_schedule_id_company_id",
                schema: "administration",
                table: "suppliers",
                columns: new[] { "payment_schedule_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_suppliers_company_id_normalized_code",
                schema: "administration",
                table: "suppliers",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "supplier_bank_accounts",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_contacts",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_documents",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_terms",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_files",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "suppliers",
                schema: "administration");

            migrationBuilder.DropColumn(
                name: "suppliers_branch_wise",
                schema: "administration",
                table: "operations_settings");
        }
    }
}
