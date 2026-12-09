using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CompanyERP.Audit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AppendOnlyActivityLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The activity log is append-only. The application role has no UPDATE or DELETE privilege at all; this trigger refuses
            // both for everyone else too, the owner included, so history cannot be rewritten through normal operations.
            migrationBuilder.Sql("""
                CREATE FUNCTION activity.reject_activity_log_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'activity.activity_logs is append-only: % is not allowed', TG_OP
                        USING ERRCODE = 'restrict_violation';
                END;
                $$;
                """);

            migrationBuilder.Sql("""
                CREATE TRIGGER activity_logs_append_only
                BEFORE UPDATE OR DELETE ON activity.activity_logs
                FOR EACH ROW EXECUTE FUNCTION activity.reject_activity_log_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER activity_logs_append_only ON activity.activity_logs;");
            migrationBuilder.Sql("DROP FUNCTION activity.reject_activity_log_change();");
        }
    }
}
