using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProductCertificates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "product_certificates",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("pk_product_certificates", x => x.id);
                    table.UniqueConstraint("ak_product_certificates_id_company_id", x => new { x.id, x.company_id });
                });

            migrationBuilder.CreateTable(
                name: "product_certificate_groups",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    certificate_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_product_certificate_groups", x => x.id);
                    table.ForeignKey(
                        name: "fk_product_certificate_groups_product_certificates_certificate",
                        columns: x => new { x.certificate_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "product_certificates",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_certificate_groups_product_groups_product_group_id_",
                        columns: x => new { x.product_group_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "product_groups",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfq_line_certificates",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    rfq_line_id = table.Column<long>(type: "bigint", nullable: false),
                    certificate_id = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("pk_rfq_line_certificates", x => x.id);
                    table.ForeignKey(
                        name: "fk_rfq_line_certificates_product_certificates_certificate_id_c",
                        columns: x => new { x.certificate_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "product_certificates",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfq_line_certificates_rfq_lines_rfq_line_id_company_id",
                        columns: x => new { x.rfq_line_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "rfq_lines",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_product_certificate_groups_certificate_id_company_id",
                schema: "administration",
                table: "product_certificate_groups",
                columns: new[] { "certificate_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_product_certificate_groups_company_id",
                schema: "administration",
                table: "product_certificate_groups",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_certificate_groups_group",
                schema: "administration",
                table: "product_certificate_groups",
                column: "product_group_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_certificate_groups_product_group_id_company_id",
                schema: "administration",
                table: "product_certificate_groups",
                columns: new[] { "product_group_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_product_certificate_groups_certificate_group",
                schema: "administration",
                table: "product_certificate_groups",
                columns: new[] { "certificate_id", "product_group_id" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_product_certificates_company_id",
                schema: "administration",
                table: "product_certificates",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ux_product_certificates_company_code",
                schema: "administration",
                table: "product_certificates",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_product_certificates_company_name",
                schema: "administration",
                table: "product_certificates",
                columns: new[] { "company_id", "normalized_name" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_line_certificates_certificate",
                schema: "administration",
                table: "rfq_line_certificates",
                column: "certificate_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_line_certificates_certificate_id_company_id",
                schema: "administration",
                table: "rfq_line_certificates",
                columns: new[] { "certificate_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfq_line_certificates_company_id",
                schema: "administration",
                table: "rfq_line_certificates",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_line_certificates_rfq_line_id_company_id",
                schema: "administration",
                table: "rfq_line_certificates",
                columns: new[] { "rfq_line_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_rfq_line_certificates_line_certificate",
                schema: "administration",
                table: "rfq_line_certificates",
                columns: new[] { "rfq_line_id", "certificate_id" },
                unique: true,
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "product_certificate_groups",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "rfq_line_certificates",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "product_certificates",
                schema: "administration");
        }
    }
}
