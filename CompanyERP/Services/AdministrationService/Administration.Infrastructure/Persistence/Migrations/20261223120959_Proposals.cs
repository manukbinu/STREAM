using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Proposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "proposal_body",
                schema: "administration",
                table: "rfq_settings",
                type: "character varying(10000)",
                maxLength: 10000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "proposal_subject",
                schema: "administration",
                table: "rfq_settings",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "proposal_vat_percent",
                schema: "administration",
                table: "rfq_settings",
                type: "numeric(6,3)",
                nullable: true);

            // A company that has settings already starts with the same VAT as one that has none (RfqSettings.DefaultProposalVatPercent). It is not the column's default: empty means that there is no VAT line.
            migrationBuilder.Sql("UPDATE administration.rfq_settings SET proposal_vat_percent = 5;");

            migrationBuilder.AddColumn<string>(
                name: "closed_as",
                schema: "administration",
                table: "price_comparisons",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "closed_as",
                schema: "administration",
                table: "cost_sheets",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "proposals",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rfq_id = table.Column<long>(type: "bigint", nullable: false),
                    cost_sheet_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    latest_revision = table.Column<int>(type: "integer", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    replied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    customer_order_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    customer_order_date = table.Column<DateOnly>(type: "date", nullable: true),
                    not_accepted_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    reopen_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by = table.Column<long>(type: "bigint", nullable: true),
                    decided_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("pk_proposals", x => x.id);
                    table.UniqueConstraint("ak_proposals_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_proposals_customer_order", "status = 'Finalised' OR (customer_order_number IS NULL AND customer_order_date IS NULL)");
                    table.CheckConstraint("ck_proposals_decided", "num_nonnulls(decided_at, decided_by, decided_by_name) IN (0, 3) AND (status IN ('Draft', 'Sent') OR decided_at IS NOT NULL)");
                    table.CheckConstraint("ck_proposals_latest_revision", "latest_revision BETWEEN 0 AND 99");
                    table.CheckConstraint("ck_proposals_not_accepted_reason", "(status = 'NotAccepted') = (not_accepted_reason IS NOT NULL)");
                    table.CheckConstraint("ck_proposals_sent", "sent_at IS NOT NULL OR (status = 'Draft' AND latest_revision = 0)");
                    table.CheckConstraint("ck_proposals_status", "status IN ('Draft', 'Sent', 'Finalised', 'NotAccepted')");
                    table.ForeignKey(
                        name: "fk_proposals_branches_branch_id_company_id",
                        columns: x => new { x.branch_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "branches",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proposals_cost_sheets_cost_sheet_id_company_id",
                        columns: x => new { x.cost_sheet_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "cost_sheets",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proposals_rfqs_rfq_id_company_id",
                        columns: x => new { x.rfq_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfqs",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_revisions",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    proposal_id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    change_note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    made_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    validity_days = table.Column<int>(type: "integer", nullable: true),
                    vat_percent = table.Column<decimal>(type: "numeric(6,3)", nullable: true),
                    payment_terms = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    delivery_terms = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    contact_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    words = table.Column<string>(type: "jsonb", nullable: false),
                    recipient = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    cc = table.Column<string>(type: "jsonb", nullable: false),
                    subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    body = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    sending = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    sent_way = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sent_by = table.Column<long>(type: "bigint", nullable: true),
                    sent_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    resends = table.Column<int>(type: "integer", nullable: false),
                    returned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    document_date = table.Column<DateOnly>(type: "date", nullable: true),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    item_count = table.Column<int>(type: "integer", nullable: true),
                    offered_count = table.Column<int>(type: "integer", nullable: true),
                    total = table.Column<decimal>(type: "numeric(24,3)", nullable: true),
                    vat_amount = table.Column<decimal>(type: "numeric(24,3)", nullable: true),
                    total_with_vat = table.Column<decimal>(type: "numeric(24,3)", nullable: true),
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
                    table.PrimaryKey("pk_proposal_revisions", x => x.id);
                    table.UniqueConstraint("ak_proposal_revisions_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_proposal_revisions_attempts", "attempts >= 0 AND resends >= 0");
                    table.CheckConstraint("ck_proposal_revisions_cc_is_array", "jsonb_typeof(cc) = 'array'");
                    table.CheckConstraint("ck_proposal_revisions_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_proposal_revisions_kept", "num_nonnulls(document_date, currency, item_count, offered_count, total, total_with_vat) IN (0, 6) AND (sending IN ('NotSent', 'Failed') OR document_date IS NOT NULL)");
                    table.CheckConstraint("ck_proposal_revisions_number", "number BETWEEN 0 AND 99");
                    table.CheckConstraint("ck_proposal_revisions_sending", "sending IN ('NotSent', 'Sending', 'Sent', 'Failed', 'Undelivered', 'AnotherWay')");
                    table.CheckConstraint("ck_proposal_revisions_sent", "(sending IN ('Sent', 'Undelivered', 'AnotherWay')) = (sent_at IS NOT NULL) AND (sent_at IS NULL OR num_nonnulls(sent_by, sent_by_name) = 2)");
                    table.CheckConstraint("ck_proposal_revisions_sent_way", "(sending = 'AnotherWay') = (sent_way IS NOT NULL)");
                    table.CheckConstraint("ck_proposal_revisions_total", "total IS NULL OR total + COALESCE(vat_amount, 0) = total_with_vat");
                    table.CheckConstraint("ck_proposal_revisions_valid_until", "valid_until IS NULL OR valid_until > document_date");
                    table.CheckConstraint("ck_proposal_revisions_validity_days", "validity_days IS NULL OR validity_days BETWEEN 1 AND 999");
                    table.CheckConstraint("ck_proposal_revisions_vat", "(vat_amount IS NOT NULL) = (document_date IS NOT NULL AND vat_percent IS NOT NULL)");
                    table.CheckConstraint("ck_proposal_revisions_vat_percent", "vat_percent IS NULL OR vat_percent BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_proposal_revisions_words_is_array", "jsonb_typeof(words) = 'array'");
                    table.ForeignKey(
                        name: "fk_proposal_revisions_proposals_proposal_id_company_id",
                        columns: x => new { x.proposal_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "proposals",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_lines",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    revision_id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    customer_line_reference = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    material_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    specification = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    manufacturer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    part_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", nullable: false),
                    unit_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    delivery_days = table.Column<int>(type: "integer", nullable: true),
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
                    table.PrimaryKey("pk_proposal_lines", x => x.id);
                    table.CheckConstraint("ck_proposal_lines_delivery_days", "delivery_days IS NULL OR delivery_days >= 0");
                    table.CheckConstraint("ck_proposal_lines_number", "number >= 1");
                    table.CheckConstraint("ck_proposal_lines_price", "num_nonnulls(unit_price, amount) IN (0, 2) AND (unit_price IS NULL OR (unit_price >= 0 AND amount >= 0))");
                    table.CheckConstraint("ck_proposal_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_proposal_lines_proposal_revisions_revision_id_company_id",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "proposal_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_mails",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    proposal_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_proposal_mails", x => x.id);
                    table.UniqueConstraint("ak_proposal_mails_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_proposal_mails_direction", "direction IN ('Received', 'Sent')");
                    table.CheckConstraint("ck_proposal_mails_message_id", "direction = 'Sent' OR message_id IS NOT NULL");
                    table.CheckConstraint("ck_proposal_mails_notes_is_array", "jsonb_typeof(notes) = 'array'");
                    table.ForeignKey(
                        name: "fk_proposal_mails_proposal_revisions_revision_id_company_id",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "proposal_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proposal_mails_proposals_proposal_id_company_id",
                        columns: x => new { x.proposal_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "proposals",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_terms",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    revision_id = table.Column<long>(type: "bigint", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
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
                    table.PrimaryKey("pk_proposal_terms", x => x.id);
                    table.CheckConstraint("ck_proposal_terms_position", "position >= 1");
                    table.ForeignKey(
                        name: "fk_proposal_terms_proposal_revisions_revision_id_company_id",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "proposal_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_files",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    proposal_id = table.Column<long>(type: "bigint", nullable: true),
                    revision_id = table.Column<long>(type: "bigint", nullable: true),
                    mail_id = table.Column<long>(type: "bigint", nullable: true),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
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
                    table.PrimaryKey("pk_proposal_files", x => x.id);
                    table.CheckConstraint("ck_proposal_files_checksum", "checksum ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_proposal_files_kind", "kind IN ('Mail', 'Person', 'Document', 'Order')");
                    table.CheckConstraint("ck_proposal_files_mail", "(kind = 'Mail') = (mail_id IS NOT NULL)");
                    table.CheckConstraint("ck_proposal_files_owner", "(proposal_id IS NULL) = (revision_id IS NULL) AND (proposal_id IS NOT NULL OR kind = 'Person')");
                    table.CheckConstraint("ck_proposal_files_size", "size_bytes > 0");
                    table.CheckConstraint("ck_proposal_files_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
                    table.ForeignKey(
                        name: "fk_proposal_files_proposal_mails_mail_id_company_id",
                        columns: x => new { x.mail_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "proposal_mails",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proposal_files_proposal_revisions_revision_id_company_id",
                        columns: x => new { x.revision_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "proposal_revisions",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proposal_files_proposals_proposal_id_company_id",
                        columns: x => new { x.proposal_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "proposals",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_settings_proposal_vat_percent",
                schema: "administration",
                table: "rfq_settings",
                sql: "proposal_vat_percent IS NULL OR proposal_vat_percent BETWEEN 0 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "ck_price_comparisons_closed_as",
                schema: "administration",
                table: "price_comparisons",
                sql: "closed_as IS NULL OR (closed_as IN ('Finalised', 'NotAccepted') AND status = 'Completed')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cost_sheets_closed_as",
                schema: "administration",
                table: "cost_sheets",
                sql: "closed_as IS NULL OR (closed_as IN ('Finalised', 'NotAccepted') AND status = 'Approved')");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_files_company_id",
                schema: "administration",
                table: "proposal_files",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_files_mail_id_company_id",
                schema: "administration",
                table: "proposal_files",
                columns: new[] { "mail_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_proposal_files_proposal_id_company_id",
                schema: "administration",
                table: "proposal_files",
                columns: new[] { "proposal_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_proposal_files_revision_id_company_id",
                schema: "administration",
                table: "proposal_files",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_proposal_files_storage_name",
                schema: "administration",
                table: "proposal_files",
                column: "storage_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_proposal_lines_company_id",
                schema: "administration",
                table: "proposal_lines",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_lines_revision_id_company_id",
                schema: "administration",
                table: "proposal_lines",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_proposal_lines_revision_key",
                schema: "administration",
                table: "proposal_lines",
                columns: new[] { "revision_id", "key" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_proposal_lines_revision_number",
                schema: "administration",
                table: "proposal_lines",
                columns: new[] { "revision_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_mails_company_id",
                schema: "administration",
                table: "proposal_mails",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_mails_proposal_id_company_id",
                schema: "administration",
                table: "proposal_mails",
                columns: new[] { "proposal_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_proposal_mails_revision_id_company_id",
                schema: "administration",
                table: "proposal_mails",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_proposal_mails_message_id",
                schema: "administration",
                table: "proposal_mails",
                column: "message_id",
                unique: true,
                filter: "is_deleted = false AND message_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_revisions_company_id",
                schema: "administration",
                table: "proposal_revisions",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_revisions_proposal_id_company_id",
                schema: "administration",
                table: "proposal_revisions",
                columns: new[] { "proposal_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_proposal_revisions_proposal_number",
                schema: "administration",
                table: "proposal_revisions",
                columns: new[] { "proposal_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_terms_company_id",
                schema: "administration",
                table: "proposal_terms",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_terms_revision_id_company_id",
                schema: "administration",
                table: "proposal_terms",
                columns: new[] { "revision_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_proposal_terms_revision_position",
                schema: "administration",
                table: "proposal_terms",
                columns: new[] { "revision_id", "position" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_proposals_branch_id_company_id",
                schema: "administration",
                table: "proposals",
                columns: new[] { "branch_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_proposals_company_id",
                schema: "administration",
                table: "proposals",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_proposals_cost_sheet_id_company_id",
                schema: "administration",
                table: "proposals",
                columns: new[] { "cost_sheet_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_proposals_rfq_id_company_id",
                schema: "administration",
                table: "proposals",
                columns: new[] { "rfq_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_proposals_company_number",
                schema: "administration",
                table: "proposals",
                columns: new[] { "company_id", "number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_proposals_rfq",
                schema: "administration",
                table: "proposals",
                column: "rfq_id",
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "proposal_files",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "proposal_lines",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "proposal_terms",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "proposal_mails",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "proposal_revisions",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "proposals",
                schema: "administration");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_settings_proposal_vat_percent",
                schema: "administration",
                table: "rfq_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_price_comparisons_closed_as",
                schema: "administration",
                table: "price_comparisons");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cost_sheets_closed_as",
                schema: "administration",
                table: "cost_sheets");

            migrationBuilder.DropColumn(
                name: "proposal_body",
                schema: "administration",
                table: "rfq_settings");

            migrationBuilder.DropColumn(
                name: "proposal_subject",
                schema: "administration",
                table: "rfq_settings");

            migrationBuilder.DropColumn(
                name: "proposal_vat_percent",
                schema: "administration",
                table: "rfq_settings");

            migrationBuilder.DropColumn(
                name: "closed_as",
                schema: "administration",
                table: "price_comparisons");

            migrationBuilder.DropColumn(
                name: "closed_as",
                schema: "administration",
                table: "cost_sheets");
        }
    }
}
