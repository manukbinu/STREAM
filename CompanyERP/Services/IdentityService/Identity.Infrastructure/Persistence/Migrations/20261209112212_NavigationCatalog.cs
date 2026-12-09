using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NavigationCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_personal",
                schema: "identity",
                table: "permission_nodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_personal",
                schema: "identity",
                table: "permission_nodes");
        }
    }
}
