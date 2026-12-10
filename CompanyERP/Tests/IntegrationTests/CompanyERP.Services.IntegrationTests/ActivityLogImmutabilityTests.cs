using CompanyERP.Audit.Domain.Activity;
using CompanyERP.Audit.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Nothing that has been written to the activity log can be rewritten or removed, by anyone, and each of the two things that guarantee it is shown to hold on its own,
/// on the real <c>activitylog_test</c> database: the application role has no privilege to update, delete or truncate the log; and a trigger refuses all three even for
/// the owner, who has the privileges. (A request cannot do either: there is no route that writes to an entry, which <see cref="ActivityLogAccessTests"/> shows.)
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ActivityLogImmutabilityTests(PlatformFixture platform)
{
    private const string InsufficientPrivilege = "42501";
    private const string RestrictViolation = "23001";

    private async Task<(Guid EventId, long Id)> OneEntryAsync(string description = "as it was written")
    {
        var entry = new ProbeEntry { EntityName = AuditProbe.NewEntity("Immutable"), RecordId = "1", ActionDescription = description, UserId = 7 };
        await AuditProbe.IngestAsync(platform, entry);
        return (entry.EventId, (await AuditProbe.IdsOfEventsAsync([entry.EventId]))[entry.EventId]);
    }

    private static async Task<string?> TryAsync(string connectionString, string sql, params (string Name, object Value)[] parameters)
    {
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand(sql, connection);
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value);
            }

            await command.ExecuteNonQueryAsync(Ct);
            return null;
        }
        catch (PostgresException exception)
        {
            return $"{exception.SqlState}: {exception.MessageText}";
        }
    }

    private static async Task<string> ScalarAsync(string connectionString, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return Convert.ToString(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    // ---- The privilege ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_application_role_has_no_privilege_to_update_delete_or_truncate_the_log_only_to_append_and_read()
    {
        const string Table = "activity.activity_logs";
        const string Role = "erp_activity_app";

        async Task<string> HasAsync(string privilege) =>
            await ScalarAsync(TestDatabases.ActivityOwner, "SELECT has_table_privilege(@role, @table, @privilege)", ("role", Role), ("table", Table), ("privilege", privilege));

        (await HasAsync("INSERT")).ShouldBe("True");
        (await HasAsync("SELECT")).ShouldBe("True");
        (await HasAsync("UPDATE")).ShouldBe("False");
        (await HasAsync("DELETE")).ShouldBe("False");
        (await HasAsync("TRUNCATE")).ShouldBe("False");
        (await HasAsync("REFERENCES")).ShouldBe("False");
        (await HasAsync("TRIGGER")).ShouldBe("False", "it could not even attach a trigger of its own, nor remove ours");
    }

    [Fact]
    public async Task The_application_role_is_refused_by_the_database_when_it_tries_to_update_or_delete_an_entry()
    {
        var (_, id) = await OneEntryAsync();

        (await TryAsync(TestDatabases.ActivityApp, "UPDATE activity.activity_logs SET action_description = 'rewritten' WHERE id = @id", ("id", id)))
            .ShouldStartWith(InsufficientPrivilege);
        (await TryAsync(TestDatabases.ActivityApp, "UPDATE activity.activity_logs SET username = 'somebody else', user_id = 1", ("id", id)))
            .ShouldStartWith(InsufficientPrivilege, customMessage: "nor every entry at once");
        (await TryAsync(TestDatabases.ActivityApp, "DELETE FROM activity.activity_logs WHERE id = @id", ("id", id))).ShouldStartWith(InsufficientPrivilege);
        (await TryAsync(TestDatabases.ActivityApp, "DELETE FROM activity.activity_logs")).ShouldStartWith(InsufficientPrivilege);
        (await TryAsync(TestDatabases.ActivityApp, "TRUNCATE activity.activity_logs")).ShouldStartWith(InsufficientPrivilege);
        (await TryAsync(TestDatabases.ActivityApp, "DROP TABLE activity.activity_logs")).ShouldStartWith(InsufficientPrivilege);

        (await ScalarAsync(TestDatabases.ActivityOwner, "SELECT action_description FROM activity.activity_logs WHERE id = @id", ("id", id))).ShouldBe("as it was written");
    }

    [Fact]
    public async Task The_audit_service_itself_connects_as_that_role_and_its_own_code_cannot_rewrite_or_remove_an_entry_either()
    {
        var (_, id) = await OneEntryAsync();
        await using var scope = platform.Audit.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();

        (await ScalarAsync(TestDatabases.ActivityOwner, "SELECT current_user")).ShouldBe("erp_activity_owner");
        db.Database.GetDbConnection().ConnectionString.ShouldContain("erp_activity_app", Case.Insensitive, "the service runs as the role that cannot");

        // A bulk update and a bulk delete.
        var update = await Should.ThrowAsync<PostgresException>(() => db.ActivityLogs.Where(log => log.Id == id).ExecuteUpdateAsync(set => set.SetProperty(log => log.ActionDescription, "rewritten"), Ct));
        update.SqlState.ShouldBe(InsufficientPrivilege);
        var delete = await Should.ThrowAsync<PostgresException>(() => db.ActivityLogs.Where(log => log.Id == id).ExecuteDeleteAsync(Ct));
        delete.SqlState.ShouldBe(InsufficientPrivilege);

        // Changing a tracked entry, and removing one (which the platform turns into a soft delete: an update).
        var tracked = await db.ActivityLogs.SingleAsync(log => log.Id == id, Ct);
        db.Entry(tracked).Property(nameof(ActivityLog.ActionDescription)).CurrentValue = "rewritten";
        db.Entry(tracked).Property(nameof(ActivityLog.ActionDescription)).IsModified = true;
        (await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct))).InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(InsufficientPrivilege);

        db.ChangeTracker.Clear();
        var toRemove = await db.ActivityLogs.SingleAsync(log => log.Id == id, Ct);
        db.ActivityLogs.Remove(toRemove);
        (await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct))).InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(InsufficientPrivilege);

        (await ScalarAsync(TestDatabases.ActivityOwner, "SELECT action_description || ' ' || is_deleted::text FROM activity.activity_logs WHERE id = @id", ("id", id))).ShouldBe("as it was written false");
    }

    // ---- The trigger ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Even_the_owner_who_holds_every_privilege_is_stopped_by_the_trigger()
    {
        var (_, id) = await OneEntryAsync();

        // The owner may do these things as far as privileges go ...
        foreach (var privilege in new[] { "UPDATE", "DELETE", "TRUNCATE" })
        {
            (await ScalarAsync(TestDatabases.ActivityOwner, "SELECT has_table_privilege('erp_activity_owner', 'activity.activity_logs', @privilege)", ("privilege", privilege)))
                .ShouldBe("True", privilege);
        }

        // ... and is refused all the same, by the trigger, with its own error.
        var update = await TryAsync(TestDatabases.ActivityOwner, "UPDATE activity.activity_logs SET action_description = 'rewritten' WHERE id = @id", ("id", id));
        var delete = await TryAsync(TestDatabases.ActivityOwner, "DELETE FROM activity.activity_logs WHERE id = @id", ("id", id));
        var truncate = await TryAsync(TestDatabases.ActivityOwner, "TRUNCATE activity.activity_logs");

        update.ShouldStartWith(RestrictViolation);
        update.ShouldContain("append-only");
        update.ShouldContain("UPDATE");
        delete.ShouldStartWith(RestrictViolation);
        delete.ShouldContain("DELETE");
        truncate.ShouldStartWith(RestrictViolation);
        truncate.ShouldContain("TRUNCATE");

        (await ScalarAsync(TestDatabases.ActivityOwner, "SELECT action_description FROM activity.activity_logs WHERE id = @id", ("id", id))).ShouldBe("as it was written");
    }

    [Fact]
    public async Task The_trigger_refuses_every_change_to_every_entry_not_only_the_ones_somebody_names()
    {
        await OneEntryAsync();

        (await TryAsync(TestDatabases.ActivityOwner, "UPDATE activity.activity_logs SET is_deleted = true")).ShouldStartWith(RestrictViolation, customMessage: "not even a soft delete");
        (await TryAsync(TestDatabases.ActivityOwner, "UPDATE activity.activity_logs SET modified_by = 1, modified_at = now()")).ShouldStartWith(RestrictViolation, customMessage: "not even the audit columns");
        (await TryAsync(TestDatabases.ActivityOwner, "DELETE FROM activity.activity_logs")).ShouldStartWith(RestrictViolation);
    }

    // ---- The one table that is not the log -----------------------------------------------------------------------------------

    [Fact]
    public async Task The_reports_of_the_sources_may_be_replaced_by_the_application_role_but_not_removed_and_the_log_is_not_one_of_them()
    {
        var report = new { service = "gateway", pending = 0, parked = 0, oldestPendingSeconds = 0, lastDeliveredAt = (DateTimeOffset?)null, reportedAt = TimeProvider.System.GetUtcNow() };
        (await AuditProbe.InternalAsync(platform, HttpMethod.Post, CompanyERP.Contracts.Activity.InternalRoutes.SourceStatus, report)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await TryAsync(TestDatabases.ActivityApp, "UPDATE activity.source_statuses SET pending = 0 WHERE service = 'gateway'")).ShouldBeNull("the latest report replaces the one before");
        (await TryAsync(TestDatabases.ActivityApp, "DELETE FROM activity.source_statuses")).ShouldStartWith(InsufficientPrivilege);
        (await TryAsync(TestDatabases.ActivityApp, "TRUNCATE activity.source_statuses")).ShouldStartWith(InsufficientPrivilege);
        (await ScalarAsync(TestDatabases.ActivityOwner, "SELECT has_table_privilege('erp_activity_app', 'activity.activity_logs', 'UPDATE')")).ShouldBe("False");
    }
}
