using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Persistence.Tests;

/// <summary>
/// Each PostgreSQL role is confined to what it needs, proven by actually connecting as it and trying to do more. The failures we
/// expect are PostgreSQL's own: 42501 (insufficient privilege) and 23001 (the append-only trigger).
/// </summary>
public sealed class PrivilegeTests
{
    private const string InsufficientPrivilege = "42501";
    private const string RestrictViolation = "23001";

    /// <summary>Runs one statement as a role. Returns null on success, or the SQLSTATE of PostgreSQL's refusal.</summary>
    private static async Task<string?> TryAsync(string connectionString, string sql)
    {
        await TestDatabases.EnsureMigratedAsync();

        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync(Ct);
            return null;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
    }

    private static async Task<string?> ScalarAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToString(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string NewActivityInsert(Guid eventId) =>
        $"""
        INSERT INTO activity.activity_logs (event_id, source_service, activity_type, action_description, activity_date_time, created_by, created_at)
        VALUES ('{eventId}', 'tests', 'SystemEvent', 'privilege test', now(), 1, now())
        """;

    [Fact]
    public async Task The_roles_cannot_create_databases_or_roles_and_are_not_superusers()
    {
        await TestDatabases.EnsureMigratedAsync();

        var risky = await ScalarAsync(TestDatabases.MainOwner, $"""
            SELECT count(*) FROM pg_roles
            WHERE rolname IN ('{DatabaseRoles.MainOwner}', '{DatabaseRoles.IdentityApp}', '{DatabaseRoles.AdministrationApp}', '{DatabaseRoles.ActivityOwner}', '{DatabaseRoles.ActivityApp}')
              AND (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls)
            """);

        risky.ShouldBe("0");
    }

    // ---- Identity service -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_identity_role_can_read_and_write_its_own_schema()
    {
        var username = $"privilege-{Guid.NewGuid():N}";

        (await TryAsync(TestDatabases.IdentityApp, "SELECT count(*) FROM identity.users")).ShouldBeNull();

        (await TryAsync(TestDatabases.IdentityApp, $"""
            INSERT INTO identity.users (id, username, display_name, is_active, is_system, created_by, created_at)
            VALUES (nextval('identity.id_hilo'), '{username}', 'Privilege Test', true, false, 1, now())
            """)).ShouldBeNull();

        (await TryAsync(TestDatabases.IdentityApp, $"DELETE FROM identity.users WHERE username = '{username}'")).ShouldBeNull();
    }

    [Theory]
    [InlineData("SELECT 1 FROM administration.outbox_messages LIMIT 1")]
    [InlineData("INSERT INTO administration.outbox_messages (id) VALUES (1)")]
    [InlineData("CREATE TABLE identity.intruder (x int)")]
    [InlineData("CREATE TABLE public.intruder (x int)")]
    [InlineData("SELECT * FROM identity.__ef_migrations_history")]
    [InlineData("DELETE FROM identity.__ef_migrations_history")]
    [InlineData("ALTER TABLE identity.users ADD COLUMN intruder int")]
    [InlineData("TRUNCATE identity.users")]
    [InlineData("DROP TABLE identity.users")]
    public async Task The_identity_role_is_refused_everything_outside_its_data(string sql)
    {
        (await TryAsync(TestDatabases.IdentityApp, sql)).ShouldBe(InsufficientPrivilege);
    }

    // ---- Administration service -------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_administration_role_can_read_its_own_schema()
    {
        (await TryAsync(TestDatabases.AdministrationApp, "SELECT count(*) FROM administration.outbox_messages")).ShouldBeNull();
    }

    [Theory]
    [InlineData("SELECT 1 FROM identity.users LIMIT 1")]
    [InlineData("UPDATE identity.users SET display_name = 'hacked'")]
    [InlineData("CREATE TABLE administration.intruder (x int)")]
    [InlineData("SELECT * FROM administration.__ef_migrations_history")]
    [InlineData("TRUNCATE administration.outbox_messages")]
    public async Task The_administration_role_is_refused_everything_outside_its_data(string sql)
    {
        (await TryAsync(TestDatabases.AdministrationApp, sql)).ShouldBe(InsufficientPrivilege);
    }

    // ---- Audit service: append and read only ------------------------------------------------------------------------------

    [Fact]
    public async Task The_audit_role_can_append_and_read_the_log()
    {
        var eventId = Guid.NewGuid();

        (await TryAsync(TestDatabases.ActivityApp, NewActivityInsert(eventId))).ShouldBeNull("appending must work, with no extra sequence privilege");
        (await ScalarAsync(TestDatabases.ActivityApp, $"SELECT count(*) FROM activity.activity_logs WHERE event_id = '{eventId}'")).ShouldBe("1");
    }

    [Theory]
    [InlineData("UPDATE activity.activity_logs SET action_description = 'rewritten history'")]
    [InlineData("DELETE FROM activity.activity_logs")]
    [InlineData("TRUNCATE activity.activity_logs")]
    [InlineData("DROP TABLE activity.activity_logs")]
    [InlineData("ALTER TABLE activity.activity_logs DISABLE TRIGGER ALL")]
    [InlineData("CREATE TABLE activity.intruder (x int)")]
    [InlineData("SELECT * FROM activity.__ef_migrations_history")]
    public async Task The_audit_role_cannot_rewrite_or_destroy_history(string sql)
    {
        (await TryAsync(TestDatabases.ActivityApp, sql)).ShouldBe(InsufficientPrivilege);
    }

    [Fact]
    public async Task Even_the_owner_cannot_update_or_delete_a_log_row_because_the_log_is_append_only()
    {
        var eventId = Guid.NewGuid();
        (await TryAsync(TestDatabases.ActivityApp, NewActivityInsert(eventId))).ShouldBeNull();

        (await TryAsync(TestDatabases.ActivityOwner, $"UPDATE activity.activity_logs SET action_description = 'rewritten' WHERE event_id = '{eventId}'"))
            .ShouldBe(RestrictViolation);
        (await TryAsync(TestDatabases.ActivityOwner, $"DELETE FROM activity.activity_logs WHERE event_id = '{eventId}'"))
            .ShouldBe(RestrictViolation);

        (await ScalarAsync(TestDatabases.ActivityOwner, $"SELECT action_description FROM activity.activity_logs WHERE event_id = '{eventId}'"))
            .ShouldBe("privilege test");
    }

    [Fact]
    public async Task The_same_event_cannot_be_stored_twice()
    {
        var eventId = Guid.NewGuid();
        (await TryAsync(TestDatabases.ActivityApp, NewActivityInsert(eventId))).ShouldBeNull();

        (await TryAsync(TestDatabases.ActivityApp, NewActivityInsert(eventId))).ShouldBe("23505"); // unique_violation
    }

    // ---- The two databases are walled off from each other -----------------------------------------------------------------

    [Fact]
    public async Task The_main_roles_cannot_even_connect_to_the_activity_database_and_vice_versa()
    {
        await TestDatabases.EnsureMigratedAsync();

        foreach (var role in new[] { DatabaseRoles.MainOwner, DatabaseRoles.IdentityApp, DatabaseRoles.AdministrationApp })
        {
            (await TryAsync(TestDatabases.ConnectionString(role, TestDatabases.ActivityDatabase), "SELECT 1")).ShouldBe(InsufficientPrivilege, role);
        }

        foreach (var role in new[] { DatabaseRoles.ActivityOwner, DatabaseRoles.ActivityApp })
        {
            (await TryAsync(TestDatabases.ConnectionString(role, TestDatabases.MainDatabase), "SELECT 1")).ShouldBe(InsufficientPrivilege, role);
        }
    }
}
