using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RfqBidAdditionalDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_bid_documents_document_type",
                schema: "administration",
                table: "rfq_bid_documents");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_bid_documents_kind",
                schema: "administration",
                table: "rfq_bid_documents");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_bid_documents_document_type",
                schema: "administration",
                table: "rfq_bid_documents",
                sql: "(kind IN ('Principal', 'TechnicalAdditional', 'IcvAdditional') OR document_type_id IS NULL) AND (kind NOT IN ('Principal', 'TechnicalAdditional', 'IcvAdditional') OR rfq_id IS NULL OR document_type_id IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_bid_documents_kind",
                schema: "administration",
                table: "rfq_bid_documents",
                sql: "kind IN ('TechnicalBid', 'Catalogue', 'TazizDocument', 'TechnicalQualification', 'CommercialQualification', 'PowerOfAttorney', 'IcvCertificate', 'EmiratizationReport', 'Principal', 'TechnicalAdditional', 'IcvAdditional')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_bid_documents_document_type",
                schema: "administration",
                table: "rfq_bid_documents");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_bid_documents_kind",
                schema: "administration",
                table: "rfq_bid_documents");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_bid_documents_document_type",
                schema: "administration",
                table: "rfq_bid_documents",
                sql: "(kind = 'Principal' OR document_type_id IS NULL) AND (kind <> 'Principal' OR rfq_id IS NULL OR document_type_id IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_bid_documents_kind",
                schema: "administration",
                table: "rfq_bid_documents",
                sql: "kind IN ('TechnicalBid', 'Catalogue', 'TazizDocument', 'TechnicalQualification', 'CommercialQualification', 'PowerOfAttorney', 'IcvCertificate', 'EmiratizationReport', 'Principal')");
        }
    }
}
