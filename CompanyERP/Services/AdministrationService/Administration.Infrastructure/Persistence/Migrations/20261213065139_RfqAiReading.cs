using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RfqAiReading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_imports_status",
                schema: "administration",
                table: "rfq_imports");

            migrationBuilder.AddColumn<string>(
                name: "ai_model",
                schema: "administration",
                table: "rfq_imports",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "input_tokens",
                schema: "administration",
                table: "rfq_imports",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "lease_until",
                schema: "administration",
                table: "rfq_imports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "output_tokens",
                schema: "administration",
                table: "rfq_imports",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "read_attempts",
                schema: "administration",
                table: "rfq_imports",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "reading",
                schema: "administration",
                table: "rfq_imports",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_imports_status",
                schema: "administration",
                table: "rfq_imports",
                sql: "status IN ('Reading', 'Ready', 'Unreadable', 'Failed', 'Read')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rfq_imports_status",
                schema: "administration",
                table: "rfq_imports");

            migrationBuilder.DropColumn(
                name: "ai_model",
                schema: "administration",
                table: "rfq_imports");

            migrationBuilder.DropColumn(
                name: "input_tokens",
                schema: "administration",
                table: "rfq_imports");

            migrationBuilder.DropColumn(
                name: "lease_until",
                schema: "administration",
                table: "rfq_imports");

            migrationBuilder.DropColumn(
                name: "output_tokens",
                schema: "administration",
                table: "rfq_imports");

            migrationBuilder.DropColumn(
                name: "read_attempts",
                schema: "administration",
                table: "rfq_imports");

            migrationBuilder.DropColumn(
                name: "reading",
                schema: "administration",
                table: "rfq_imports");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rfq_imports_status",
                schema: "administration",
                table: "rfq_imports",
                sql: "status IN ('Reading', 'Ready', 'Unreadable', 'Failed')");
        }
    }
}
