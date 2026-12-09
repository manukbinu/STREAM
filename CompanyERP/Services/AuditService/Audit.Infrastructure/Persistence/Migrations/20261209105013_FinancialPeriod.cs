using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Audit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FinancialPeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "financial_period_id",
                schema: "activity",
                table: "activity_logs",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_activity_logs_period",
                schema: "activity",
                table: "activity_logs",
                columns: new[] { "financial_period_id", "activity_date_time" },
                descending: new[] { false, true },
                filter: "financial_period_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_activity_logs_period",
                schema: "activity",
                table: "activity_logs");

            migrationBuilder.DropColumn(
                name: "financial_period_id",
                schema: "activity",
                table: "activity_logs");
        }
    }
}
