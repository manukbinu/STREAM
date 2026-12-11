using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Customers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customers",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    inactive_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    tax_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    country_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    emirate_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    payment_schedule_id = table.Column<long>(type: "bigint", nullable: true),
                    account_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    mobile = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    fax = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    website = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    po_box = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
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
                    table.PrimaryKey("pk_customers", x => x.id);
                    table.UniqueConstraint("ak_customers_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_customers_inactive_reason", "is_active OR inactive_reason IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_customers_branches_branch_id_company_id",
                        columns: x => new { x.branch_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "branches",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customers_payment_schedules_payment_schedule_id_company_id",
                        columns: x => new { x.payment_schedule_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "payment_schedules",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_contacts",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_customer_contacts", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_contacts_customers_customer_id_company_id",
                        columns: x => new { x.customer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "customers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_files",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<long>(type: "bigint", nullable: true),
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
                    table.PrimaryKey("pk_customer_files", x => x.id);
                    table.UniqueConstraint("ak_customer_files_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_customer_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_customer_files_purpose", "purpose IN ('picture', 'document')");
                    table.CheckConstraint("ck_customer_files_size", "size_bytes > 0");
                    table.CheckConstraint("ck_customer_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
                    table.ForeignKey(
                        name: "fk_customer_files_customers_customer_id_company_id",
                        columns: x => new { x.customer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "customers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_terms",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_customer_terms", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_terms_customers_customer_id_company_id",
                        columns: x => new { x.customer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "customers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_terms_terms_and_conditions_terms_id_company_id",
                        columns: x => new { x.terms_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "terms_and_conditions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_documents",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_customer_documents", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_documents_customer_files_file_id_company_id",
                        columns: x => new { x.file_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "customer_files",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_documents_customers_customer_id_company_id",
                        columns: x => new { x.customer_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "customers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_documents_document_types_document_type_id_company_",
                        columns: x => new { x.document_type_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "document_types",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_contacts_company_id",
                schema: "administration",
                table: "customer_contacts",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_contacts_customer_id_company_id",
                schema: "administration",
                table: "customer_contacts",
                columns: new[] { "customer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_documents_company_id",
                schema: "administration",
                table: "customer_documents",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_documents_customer_id_company_id",
                schema: "administration",
                table: "customer_documents",
                columns: new[] { "customer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_documents_document_type_id_company_id",
                schema: "administration",
                table: "customer_documents",
                columns: new[] { "document_type_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_documents_file_id_company_id",
                schema: "administration",
                table: "customer_documents",
                columns: new[] { "file_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_files_company_id",
                schema: "administration",
                table: "customer_files",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_files_customer_id_company_id",
                schema: "administration",
                table: "customer_files",
                columns: new[] { "customer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_customer_files_storage_name",
                schema: "administration",
                table: "customer_files",
                column: "storage_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_terms_company_id",
                schema: "administration",
                table: "customer_terms",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_terms_customer_id_company_id",
                schema: "administration",
                table: "customer_terms",
                columns: new[] { "customer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_terms_terms_id_company_id",
                schema: "administration",
                table: "customer_terms",
                columns: new[] { "terms_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_customer_terms_customer_id_terms_id",
                schema: "administration",
                table: "customer_terms",
                columns: new[] { "customer_id", "terms_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_customers_branch_id_company_id",
                schema: "administration",
                table: "customers",
                columns: new[] { "branch_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_customers_company_id",
                schema: "administration",
                table: "customers",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_customers_payment_schedule_id_company_id",
                schema: "administration",
                table: "customers",
                columns: new[] { "payment_schedule_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_customers_company_id_normalized_code",
                schema: "administration",
                table: "customers",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_contacts",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "customer_documents",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "customer_terms",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "customer_files",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "customers",
                schema: "administration");
        }
    }
}
