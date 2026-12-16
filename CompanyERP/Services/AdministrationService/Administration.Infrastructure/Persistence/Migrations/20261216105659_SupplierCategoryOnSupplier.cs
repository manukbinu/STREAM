using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SupplierCategoryOnSupplier : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "supplier_category_id",
                schema: "administration",
                table: "suppliers",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_suppliers_supplier_category_id_company_id",
                schema: "administration",
                table: "suppliers",
                columns: new[] { "supplier_category_id", "company_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_suppliers_supplier_categories_supplier_category_id_company_",
                schema: "administration",
                table: "suppliers",
                columns: new[] { "supplier_category_id", "company_id" },
                principalSchema: "administration",
                principalTable: "supplier_categories",
                principalColumns: new[] { "id", "company_id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_suppliers_supplier_categories_supplier_category_id_company_",
                schema: "administration",
                table: "suppliers");

            migrationBuilder.DropIndex(
                name: "ix_suppliers_supplier_category_id_company_id",
                schema: "administration",
                table: "suppliers");

            migrationBuilder.DropColumn(
                name: "supplier_category_id",
                schema: "administration",
                table: "suppliers");
        }
    }
}
