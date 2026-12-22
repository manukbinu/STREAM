using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SupplierQuotations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_enquiries_attempts",
                schema: "administration",
                table: "rfq_enquiries");

            migrationBuilder.DropIndex(
                name: "ix_notifications_role_company",
                schema: "administration",
                table: "notifications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_one_addressee",
                schema: "administration",
                table: "notifications");

            migrationBuilder.AddColumn<string>(
                name: "quotation_roles",
                schema: "administration",
                table: "rfq_settings",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "delivery_failed_at",
                schema: "administration",
                table: "rfq_enquiries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "returned_at",
                schema: "administration",
                table: "rfq_enquiries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "resends",
                schema: "administration",
                table: "rfq_enquiries",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long[]>(
                name: "role_ids",
                schema: "administration",
                table: "notifications",
                type: "bigint[]",
                nullable: true);

            // A notification was for one role and is now for a list of them: the one each had is carried over before its column goes.
            migrationBuilder.Sql("UPDATE administration.notifications SET role_ids = ARRAY[role_id] WHERE role_id IS NOT NULL;");

            migrationBuilder.DropColumn(
                name: "role_id",
                schema: "administration",
                table: "notifications");

            migrationBuilder.CreateTable(
                name: "supplier_quotations",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rfq_id = table.Column<long>(type: "bigint", nullable: false),
                    supplier_id = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    latest_revision = table.Column<int>(type: "integer", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    checked_by = table.Column<long>(type: "bigint", nullable: true),
                    checked_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("pk_supplier_quotations", x => x.id);
                    table.UniqueConstraint("ak_supplier_quotations_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_supplier_quotations_latest_revision", "latest_revision BETWEEN 0 AND 99");
                    table.CheckConstraint("ck_supplier_quotations_source", "source IN ('Mail', 'Person')");
                    table.CheckConstraint("ck_supplier_quotations_status", "status IN ('New', 'Checked', 'RevisionAsked', 'SupplierToChoose')");
                    table.CheckConstraint("ck_supplier_quotations_supplier", "(status = 'SupplierToChoose') = (supplier_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_supplier_quotations_branches_branch_id_company_id",
                        columns: x => new { x.branch_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "branches",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_quotations_rfqs_rfq_id_company_id",
                        columns: x => new { x.rfq_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfqs",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_quotations_suppliers_supplier_id_company_id",
                        columns: x => new { x.supplier_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "suppliers",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_reply_inboxes",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    address = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    read_up_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    problem_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    problem_message = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    problem_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    told_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    unfiled_count = table.Column<int>(type: "integer", nullable: false),
                    last_unfiled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    counted_mails = table.Column<string[]>(type: "text[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modified_by = table.Column<long>(type: "bigint", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<long>(type: "bigint", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_reply_inboxes", x => x.id);
                    table.CheckConstraint("ck_supplier_reply_inboxes_problem", "(problem_code IS NULL) = (problem_since IS NULL)");
                    table.CheckConstraint("ck_supplier_reply_inboxes_unfiled", "unfiled_count >= 0");
                });

            migrationBuilder.CreateTable(
                name: "supplier_quotation_revisions",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    quotation_id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    body = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    reply_by = table.Column<DateOnly>(type: "date", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    delivery_terms = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    made_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    sending = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_by = table.Column<long>(type: "bigint", nullable: true),
                    sent_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    resends = table.Column<int>(type: "integer", nullable: false),
                    returned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    supplier_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    remarks = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    answered_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    prices_file_id = table.Column<long>(type: "bigint", nullable: true),
                    notes = table.Column<string>(type: "jsonb", nullable: false),
                    changes = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_supplier_quotation_revisions", x => x.id);
                    table.UniqueConstraint("ak_supplier_quotation_revisions_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_supplier_quotation_revisions_attempts", "attempts >= 0 AND resends >= 0");
                    table.CheckConstraint("ck_supplier_quotation_revisions_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_supplier_quotation_revisions_notes_is_array", "jsonb_typeof(notes) = 'array'");
                    table.CheckConstraint("ck_supplier_quotation_revisions_number", "number BETWEEN 0 AND 99");
                    table.CheckConstraint("ck_supplier_quotation_revisions_original", "number > 0 OR sending = 'Recorded'");
                    table.CheckConstraint("ck_supplier_quotation_revisions_sending", "sending IN ('Recorded', 'NotSent', 'Sending', 'Sent', 'Failed', 'Undelivered')");
                    table.CheckConstraint("ck_supplier_quotation_revisions_sent", "(sending IN ('Sent', 'Undelivered')) = (sent_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_supplier_quotation_revisions_supplier_quotations_quotation_",
                        columns: x => new { x.quotation_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "supplier_quotations",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_quotation_lines",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    revision_id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    rfq_line_id = table.Column<long>(type: "bigint", nullable: true),
                    item_id = table.Column<long>(type: "bigint", nullable: true),
                    item_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    specification = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    manufacturer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    part_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    unit_id = table.Column<long>(type: "bigint", nullable: true),
                    unit_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    required_date = table.Column<DateOnly>(type: "date", nullable: true),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    delivery_days = table.Column<int>(type: "integer", nullable: true),
                    country_of_origin = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    offered_manufacturer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    offered_part_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    remarks = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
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
                    table.PrimaryKey("pk_supplier_quotation_lines", x => x.id);
                    table.CheckConstraint("ck_supplier_quotation_lines_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_supplier_quotation_lines_delivery_days", "delivery_days IS NULL OR delivery_days >= 0");
                    table.CheckConstraint("ck_supplier_quotation_lines_number", "number >= 1");
                    table.CheckConstraint("ck_supplier_quotation_lines_quantity", "quantity > 0");
                    table.CheckConstraint("ck_supplier_quotation_lines_unit_price", "unit_price IS NULL OR unit_price >= 0");
                    table.ForeignKey(
                        name: "fk_supplier_quotation_lines_items_item_id_company_id",
                        columns: x => new { x.item_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "items",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_quotation_lines_rfq_lines_rfq_line_id_company_id",
                        columns: x => new { x.rfq_line_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfq_lines",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_quotation_lines_supplier_quotation_revisions_revis",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "supplier_quotation_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_quotation_lines_units_of_measure_unit_id_company_id",
                        columns: x => new { x.unit_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "units_of_measure",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_quotation_mails",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    quotation_id = table.Column<long>(type: "bigint", nullable: false),
                    revision_id = table.Column<long>(type: "bigint", nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    message_id = table.Column<string>(type: "character varying(998)", maxLength: 998, nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sender_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    sender_address = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    text_is_cut = table.Column<bool>(type: "boolean", nullable: false),
                    sender_is_unknown = table.Column<bool>(type: "boolean", nullable: false),
                    sender_check_failed = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_supplier_quotation_mails", x => x.id);
                    table.UniqueConstraint("ak_supplier_quotation_mails_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_supplier_quotation_mails_direction", "direction IN ('Received', 'Sent')");
                    table.CheckConstraint("ck_supplier_quotation_mails_message_id", "direction = 'Sent' OR message_id IS NOT NULL");
                    table.CheckConstraint("ck_supplier_quotation_mails_notes_is_array", "jsonb_typeof(notes) = 'array'");
                    table.ForeignKey(
                        name: "fk_supplier_quotation_mails_supplier_quotation_revisions_revis",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "supplier_quotation_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_quotation_mails_supplier_quotations_quotation_id_c",
                        columns: x => new { x.quotation_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "supplier_quotations",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_quotation_files",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    quotation_id = table.Column<long>(type: "bigint", nullable: true),
                    revision_id = table.Column<long>(type: "bigint", nullable: true),
                    mail_id = table.Column<long>(type: "bigint", nullable: true),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    file_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    storage_name = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    answers_revision = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_supplier_quotation_files", x => x.id);
                    table.CheckConstraint("ck_supplier_quotation_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_supplier_quotation_files_kind", "kind IN ('Mail', 'Person', 'Sheet')");
                    table.CheckConstraint("ck_supplier_quotation_files_mail", "(kind = 'Mail') = (mail_id IS NOT NULL)");
                    table.CheckConstraint("ck_supplier_quotation_files_owner", "(quotation_id IS NULL) = (revision_id IS NULL) AND (quotation_id IS NOT NULL OR kind = 'Person')");
                    table.CheckConstraint("ck_supplier_quotation_files_size", "size_bytes > 0");
                    table.CheckConstraint("ck_supplier_quotation_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
                    table.ForeignKey(
                        name: "fk_supplier_quotation_files_supplier_quotation_mails_mail_id_c",
                        columns: x => new { x.mail_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "supplier_quotation_mails",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_quotation_files_supplier_quotation_revisions_revis",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "supplier_quotation_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_quotation_files_supplier_quotations_quotation_id_c",
                        columns: x => new { x.quotation_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "supplier_quotations",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_settings_quotation_roles_is_array",
                schema: "administration",
                table: "rfq_settings",
                sql: "jsonb_typeof(quotation_roles) = 'array'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_enquiries_attempts",
                schema: "administration",
                table: "rfq_enquiries",
                sql: "attempts >= 0 AND resends >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_enquiries_delivery_failed",
                schema: "administration",
                table: "rfq_enquiries",
                sql: "delivery_failed_at IS NULL OR status = 'Sent'");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_role_ids",
                schema: "administration",
                table: "notifications",
                column: "role_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_one_addressee",
                schema: "administration",
                table: "notifications",
                sql: "(user_id IS NULL) <> (role_ids IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_role_ids",
                schema: "administration",
                table: "notifications",
                sql: "role_ids IS NULL OR cardinality(role_ids) > 0");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_files_company_id",
                schema: "administration",
                table: "supplier_quotation_files",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_files_mail_id_company_id",
                schema: "administration",
                table: "supplier_quotation_files",
                columns: new[] { "mail_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_files_quotation_id_company_id",
                schema: "administration",
                table: "supplier_quotation_files",
                columns: new[] { "quotation_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_files_revision_id_company_id",
                schema: "administration",
                table: "supplier_quotation_files",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_quotation_files_storage_name",
                schema: "administration",
                table: "supplier_quotation_files",
                column: "storage_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_lines_company_id",
                schema: "administration",
                table: "supplier_quotation_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_lines_item_id_company_id",
                schema: "administration",
                table: "supplier_quotation_lines",
                columns: new[] { "item_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_lines_revision_id_company_id",
                schema: "administration",
                table: "supplier_quotation_lines",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_lines_rfq_line_id_company_id",
                schema: "administration",
                table: "supplier_quotation_lines",
                columns: new[] { "rfq_line_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_lines_unit_id_company_id",
                schema: "administration",
                table: "supplier_quotation_lines",
                columns: new[] { "unit_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_quotation_lines_revision_number",
                schema: "administration",
                table: "supplier_quotation_lines",
                columns: new[] { "revision_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_mails_company_id",
                schema: "administration",
                table: "supplier_quotation_mails",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_mails_quotation_id_company_id",
                schema: "administration",
                table: "supplier_quotation_mails",
                columns: new[] { "quotation_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_mails_revision_id_company_id",
                schema: "administration",
                table: "supplier_quotation_mails",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_quotation_mails_message_id",
                schema: "administration",
                table: "supplier_quotation_mails",
                column: "message_id",
                unique: true,
                filter: "is_deleted = false AND message_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_revisions_company_id",
                schema: "administration",
                table: "supplier_quotation_revisions",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotation_revisions_quotation_id_company_id",
                schema: "administration",
                table: "supplier_quotation_revisions",
                columns: new[] { "quotation_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_quotation_revisions_quotation_number",
                schema: "administration",
                table: "supplier_quotation_revisions",
                columns: new[] { "quotation_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotations_branch_id_company_id",
                schema: "administration",
                table: "supplier_quotations",
                columns: new[] { "branch_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotations_company_id",
                schema: "administration",
                table: "supplier_quotations",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotations_rfq_id_company_id",
                schema: "administration",
                table: "supplier_quotations",
                columns: new[] { "rfq_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_quotations_supplier_id_company_id",
                schema: "administration",
                table: "supplier_quotations",
                columns: new[] { "supplier_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_quotations_company_number",
                schema: "administration",
                table: "supplier_quotations",
                columns: new[] { "company_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_supplier_quotations_rfq_supplier",
                schema: "administration",
                table: "supplier_quotations",
                columns: new[] { "rfq_id", "supplier_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_supplier_reply_inboxes_key",
                schema: "administration",
                table: "supplier_reply_inboxes",
                column: "key",
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "supplier_quotation_files",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_quotation_lines",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_reply_inboxes",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_quotation_mails",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_quotation_revisions",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "supplier_quotations",
                schema: "administration");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_settings_quotation_roles_is_array",
                schema: "administration",
                table: "rfq_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_enquiries_attempts",
                schema: "administration",
                table: "rfq_enquiries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_enquiries_delivery_failed",
                schema: "administration",
                table: "rfq_enquiries");

            migrationBuilder.DropIndex(
                name: "ix_notifications_role_ids",
                schema: "administration",
                table: "notifications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_one_addressee",
                schema: "administration",
                table: "notifications");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_role_ids",
                schema: "administration",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "quotation_roles",
                schema: "administration",
                table: "rfq_settings");

            migrationBuilder.DropColumn(
                name: "delivery_failed_at",
                schema: "administration",
                table: "rfq_enquiries");

            migrationBuilder.DropColumn(
                name: "resends",
                schema: "administration",
                table: "rfq_enquiries");

            migrationBuilder.DropColumn(
                name: "returned_at",
                schema: "administration",
                table: "rfq_enquiries");

            migrationBuilder.AddColumn<long>(
                name: "role_id",
                schema: "administration",
                table: "notifications",
                type: "bigint",
                nullable: true);

            // Back to one role: the first of the list. What was for several is then seen by fewer people, which going back cannot avoid.
            migrationBuilder.Sql("UPDATE administration.notifications SET role_id = role_ids[1] WHERE role_ids IS NOT NULL;");

            migrationBuilder.DropColumn(
                name: "role_ids",
                schema: "administration",
                table: "notifications");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_enquiries_attempts",
                schema: "administration",
                table: "rfq_enquiries",
                sql: "attempts >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_role_company",
                schema: "administration",
                table: "notifications",
                columns: new[] { "role_id", "target_company_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_one_addressee",
                schema: "administration",
                table: "notifications",
                sql: "(user_id IS NULL) <> (role_id IS NULL)");
        }
    }
}
