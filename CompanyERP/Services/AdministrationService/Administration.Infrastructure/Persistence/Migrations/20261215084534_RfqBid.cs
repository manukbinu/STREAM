using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RfqBid : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rfq_bid_documents",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    rfq_id = table.Column<long>(type: "bigint", nullable: true),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    document_type_id = table.Column<long>(type: "bigint", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_rfq_bid_documents", x => x.id);
                    table.CheckConstraint("ck_rfq_bid_documents_checksum", "checksum ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_rfq_bid_documents_document_type", "(kind = 'Principal' OR document_type_id IS NULL) AND (kind <> 'Principal' OR rfq_id IS NULL OR document_type_id IS NOT NULL)");
                    table.CheckConstraint("ck_rfq_bid_documents_kind", "kind IN ('TechnicalBid', 'Catalogue', 'TazizDocument', 'TechnicalQualification', 'CommercialQualification', 'PowerOfAttorney', 'IcvCertificate', 'EmiratizationReport', 'Principal')");
                    table.CheckConstraint("ck_rfq_bid_documents_size", "size_bytes > 0");
                    table.CheckConstraint("ck_rfq_bid_documents_storage_name", "storage_name ~ '^[0-9a-f]{32}$'");
                    table.ForeignKey(
                        name: "fk_rfq_bid_documents_document_types_document_type_id_company_id",
                        columns: x => new { x.document_type_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "document_types",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfq_bid_documents_rfqs_rfq_id_company_id",
                        columns: x => new { x.rfq_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfqs",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfq_bids",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    rfq_id = table.Column<long>(type: "bigint", nullable: false),
                    bidding_as = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    special_instructions = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    has_technical_deviation = table.Column<bool>(type: "boolean", nullable: true),
                    bid_validity_days = table.Column<int>(type: "integer", nullable: true),
                    bidder_icv_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    bidder_icv_score = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    icv_certificate_expiry = table.Column<DateOnly>(type: "date", nullable: true),
                    is_local_manufacturer = table.Column<bool>(type: "boolean", nullable: true),
                    prequalification = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    local_sourcing = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_rfq_bids", x => x.id);
                    table.CheckConstraint("ck_rfq_bids_bid_validity_days", "bid_validity_days IS NULL OR bid_validity_days BETWEEN 1 AND 999");
                    table.CheckConstraint("ck_rfq_bids_bidder_icv_score", "bidder_icv_score IS NULL OR bidder_icv_score BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_rfq_bids_bidder_icv_type", "bidder_icv_type IS NULL OR bidder_icv_type IN ('ServiceProvider', 'GoodsManufacturer')");
                    table.CheckConstraint("ck_rfq_bids_bidding_as", "bidding_as IS NULL OR bidding_as IN ('Agent', 'Direct')");
                    table.CheckConstraint("ck_rfq_bids_local_sourcing", "local_sourcing IS NULL OR local_sourcing IN ('Yes', 'Partial', 'No')");
                    table.CheckConstraint("ck_rfq_bids_prequalification", "prequalification IS NULL OR prequalification IN ('Yes', 'Partial', 'No')");
                    table.ForeignKey(
                        name: "fk_rfq_bids_rfqs_rfq_id_company_id",
                        columns: x => new { x.rfq_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfqs",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfq_principals",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    rfq_id = table.Column<long>(type: "bigint", nullable: false),
                    icv_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    structure = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    icv_score = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_rfq_principals", x => x.id);
                    table.CheckConstraint("ck_rfq_principals_icv_score", "icv_score IS NULL OR icv_score BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_rfq_principals_icv_type", "icv_type IS NULL OR icv_type IN ('ServiceProvider', 'GoodsManufacturer')");
                    table.CheckConstraint("ck_rfq_principals_structure", "structure IS NULL OR structure IN ('NotApplicable', 'Consortium', 'JointVenture')");
                    table.ForeignKey(
                        name: "fk_rfq_principals_rfqs_rfq_id_company_id",
                        columns: x => new { x.rfq_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfqs",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_bid_documents_company_id",
                schema: "administration",
                table: "rfq_bid_documents",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_bid_documents_document_type_id_company_id",
                schema: "administration",
                table: "rfq_bid_documents",
                columns: new[] { "document_type_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_bid_documents_rfq_id_company_id",
                schema: "administration",
                table: "rfq_bid_documents",
                columns: new[] { "rfq_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_bid_documents_rfq_sort_order",
                schema: "administration",
                table: "rfq_bid_documents",
                columns: new[] { "rfq_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ux_rfq_bid_documents_storage_name",
                schema: "administration",
                table: "rfq_bid_documents",
                column: "storage_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rfq_bids_company_id",
                schema: "administration",
                table: "rfq_bids",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_bids_rfq_id_company_id",
                schema: "administration",
                table: "rfq_bids",
                columns: new[] { "rfq_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_rfq_bids_rfq",
                schema: "administration",
                table: "rfq_bids",
                column: "rfq_id",
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_principals_company_id",
                schema: "administration",
                table: "rfq_principals",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_principals_rfq_id_company_id",
                schema: "administration",
                table: "rfq_principals",
                columns: new[] { "rfq_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_rfq_principals_rfq",
                schema: "administration",
                table: "rfq_principals",
                column: "rfq_id",
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rfq_bid_documents",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "rfq_bids",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "rfq_principals",
                schema: "administration");
        }
    }
}
