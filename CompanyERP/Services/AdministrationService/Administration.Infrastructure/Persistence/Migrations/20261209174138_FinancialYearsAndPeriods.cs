using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FinancialYearsAndPeriods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "financial_years",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    status_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status_changed_by = table.Column<long>(type: "bigint", nullable: true),
                    status_changed_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("pk_financial_years", x => x.id);
                    table.UniqueConstraint("ak_financial_years_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_financial_years_dates", "end_date > start_date");
                    table.CheckConstraint("ck_financial_years_status", "status IN ('Draft', 'Open', 'Closed', 'Locked')");
                });

            migrationBuilder.CreateTable(
                name: "financial_periods",
                schema: "administration",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    financial_year_id = table.Column<long>(type: "bigint", nullable: false),
                    sequence_number = table.Column<int>(type: "integer", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    normalized_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    status_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status_changed_by = table.Column<long>(type: "bigint", nullable: true),
                    status_changed_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("pk_financial_periods", x => x.id);
                    table.UniqueConstraint("ak_financial_periods_id_company_id", x => new { x.id, x.company_id });
                    table.CheckConstraint("ck_financial_periods_dates", "end_date >= start_date");
                    table.CheckConstraint("ck_financial_periods_sequence", "sequence_number >= 1");
                    table.CheckConstraint("ck_financial_periods_status", "status IN ('Draft', 'Open', 'Closed', 'Locked')");
                    table.ForeignKey(
                        name: "fk_financial_periods_financial_years_financial_year_id_company",
                        columns: x => new { x.financial_year_id, x.company_id },
                        principalSchema: "administration",
                        principalTable: "financial_years",
                        principalColumns: new[] { "id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_user_working_contexts_last_financial_period_id_working_comp",
                schema: "administration",
                table: "user_working_contexts",
                columns: new[] { "last_financial_period_id", "working_company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_financial_periods_company_id",
                schema: "administration",
                table: "financial_periods",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ix_financial_periods_financial_year_id_company_id",
                schema: "administration",
                table: "financial_periods",
                columns: new[] { "financial_year_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_financial_periods_financial_year_id_normalized_code",
                schema: "administration",
                table: "financial_periods",
                columns: new[] { "financial_year_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_financial_periods_financial_year_id_sequence_number",
                schema: "administration",
                table: "financial_periods",
                columns: new[] { "financial_year_id", "sequence_number" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_financial_years_company_id",
                schema: "administration",
                table: "financial_years",
                column: "company_id");

            migrationBuilder.CreateIndex(
                name: "ux_financial_years_company_id_normalized_code",
                schema: "administration",
                table: "financial_years",
                columns: new[] { "company_id", "normalized_code" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.AddForeignKey(
                name: "fk_user_working_contexts_financial_periods_last_financial_peri",
                schema: "administration",
                table: "user_working_contexts",
                columns: new[] { "last_financial_period_id", "working_company_id" },
                principalSchema: "administration",
                principalTable: "financial_periods",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);

            // What EF Core cannot say, written by hand: no two live years of a company overlap, and no two live periods of a company do. The handler refuses an overlap with
            // a message on the date fields, and these are what refuse it when two administrators save at the same moment and both looked first: the second save fails, whoever
            // wrote the row. A deleted row no longer holds its days, and two companies may have the same days. Both ends of a range are inside it (a period that ends on 31
            // December and one that starts on 31 December overlap).
            //
            // btree_gist is what lets a GiST index test the company for equality beside the overlap of the days. It ships with PostgreSQL and is a trusted extension, so the owner
            // role that runs this migration may install it; the application role needs no right on it to write under the constraints.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");

            migrationBuilder.Sql(
                """
                ALTER TABLE administration.financial_years
                    ADD CONSTRAINT ex_financial_years_no_overlap
                    EXCLUDE USING gist (company_id WITH =, daterange(start_date, end_date, '[]') WITH &&)
                    WHERE (is_deleted = false);
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE administration.financial_periods
                    ADD CONSTRAINT ex_financial_periods_no_overlap
                    EXCLUDE USING gist (company_id WITH =, daterange(start_date, end_date, '[]') WITH &&)
                    WHERE (is_deleted = false);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_user_working_contexts_financial_periods_last_financial_peri",
                schema: "administration",
                table: "user_working_contexts");

            // The exclusion constraints go with their tables. The extension stays: it is the database's, and other tables may use it.
            migrationBuilder.DropTable(
                name: "financial_periods",
                schema: "administration");

            migrationBuilder.DropTable(
                name: "financial_years",
                schema: "administration");

            migrationBuilder.DropIndex(
                name: "ix_user_working_contexts_last_financial_period_id_working_comp",
                schema: "administration",
                table: "user_working_contexts");
        }
    }
}
