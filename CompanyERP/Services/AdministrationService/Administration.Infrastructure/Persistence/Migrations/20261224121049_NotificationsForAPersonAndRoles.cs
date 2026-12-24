using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Administration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationsForAPersonAndRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_one_addressee",
                schema: "administration",
                table: "notifications");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_addressee",
                schema: "administration",
                table: "notifications",
                sql: "user_id IS NOT NULL OR role_ids IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notifications_addressee",
                schema: "administration",
                table: "notifications");

            // The old rule knows one addressee: a notice for a person and roles stays with the person.
            migrationBuilder.Sql("UPDATE administration.notifications SET role_ids = NULL WHERE user_id IS NOT NULL AND role_ids IS NOT NULL;");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notifications_one_addressee",
                schema: "administration",
                table: "notifications",
                sql: "(user_id IS NULL) <> (role_ids IS NULL)");
        }
    }
}
