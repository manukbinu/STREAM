using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UserMailOwnServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "host",
                schema: "identity",
                table: "user_mail_accounts",
                type: "character varying(253)",
                maxLength: 253,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "own_server",
                schema: "identity",
                table: "user_mail_accounts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "port",
                schema: "identity",
                table: "user_mail_accounts",
                type: "integer",
                nullable: false,
                defaultValue: 587);

            migrationBuilder.AddColumn<bool>(
                name: "use_tls",
                schema: "identity",
                table: "user_mail_accounts",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_mail_accounts_port",
                schema: "identity",
                table: "user_mail_accounts",
                sql: "port between 1 and 65535");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_user_mail_accounts_port",
                schema: "identity",
                table: "user_mail_accounts");

            migrationBuilder.DropColumn(
                name: "host",
                schema: "identity",
                table: "user_mail_accounts");

            migrationBuilder.DropColumn(
                name: "own_server",
                schema: "identity",
                table: "user_mail_accounts");

            migrationBuilder.DropColumn(
                name: "port",
                schema: "identity",
                table: "user_mail_accounts");

            migrationBuilder.DropColumn(
                name: "use_tls",
                schema: "identity",
                table: "user_mail_accounts");
        }
    }
}
