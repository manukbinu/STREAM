using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The activity pipeline end to end, on the real databases: a change made in a service is written to that service's outbox
/// (mainDB_test), delivered to the real Audit ingestion endpoint, and stored in the separate activitylog_test database.
/// The Audit service is reached through its internal port, with its API key, exactly as in production.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ActivityPipelineTests(PlatformFixture platform) : IAsyncLifetime
{
    private sealed record LogRow(
        string ActivityType, string? ModuleName, string? SectionName, string EntityName, string RecordId, long? UserId, string? Username,
        string Description, string? OldValues, string? NewValues, string SourceService, long CreatedBy);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    // Each test starts from an empty queue: what other tests left behind must not be counted, or delay a test's own events past a batch.
    public async ValueTask InitializeAsync() => await platform.FlushOutboxesAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static string UniqueName(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    /// <summary>A dispatcher with no memory of earlier outages, so a test is not delayed by a previous test's backoff.</summary>
    private static OutboxDispatcher<TContext> NewDispatcher<TContext>(IServiceProvider services)
        where TContext : CompanyERP.Common.Infrastructure.Persistence.ErpDbContext =>
        ActivatorUtilities.CreateInstance<OutboxDispatcher<TContext>>(services);

    private OutboxDispatcher<IdentityDbContext> IdentityDispatcher() => NewDispatcher<IdentityDbContext>(platform.Identity.Services);

    private async Task<long> CreateUserAsync(string username)
    {
        await using var scope = platform.Identity.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var user = User.Create(username, "Pipeline Test");
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user.Id;
    }

    private static async Task<List<LogRow>> LogRowsAsync(string entityName, string recordId)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT activity_type, module_name, section_name, entity_name, record_id, user_id, username, action_description,
                   old_values::text, new_values::text, source_service, created_by
            FROM activity.activity_logs WHERE entity_name = @entity AND record_id = @record ORDER BY id
            """, connection);
        command.Parameters.AddWithValue("entity", entityName);
        command.Parameters.AddWithValue("record", recordId);

        var rows = new List<LogRow>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            rows.Add(new LogRow(
                reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetInt64(5), reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.GetString(7), reader.IsDBNull(8) ? null : reader.GetString(8), reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.GetString(10), reader.GetInt64(11)));
        }

        return rows;
    }

    private static async Task<long> CountLogRowsAsync(Guid eventId)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM activity.activity_logs WHERE event_id = @id", connection);
        command.Parameters.AddWithValue("id", eventId);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private async Task<List<OutboxMessage>> OutboxRowsForAsync(string entityName, params long[] recordIds)
    {
        await using var scope = platform.Identity.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.HealthCheck);
        var rows = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Set<OutboxMessage>().AsNoTracking().ToListAsync(Ct);

        var wanted = recordIds.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToHashSet();
        return [.. rows.Where(row =>
        {
            using var document = JsonDocument.Parse(row.Payload);
            var root = document.RootElement;
            return root.TryGetProperty("entityName", out var entity) && entity.GetString() == entityName
                && root.TryGetProperty("recordId", out var record) && wanted.Contains(record.GetString() ?? string.Empty);
        })];
    }

    /// <summary>Makes pending messages due immediately (skips a backoff that real time would otherwise impose).</summary>
    private static async Task MakeDueAsync(params Guid[] eventIds)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("UPDATE identity.outbox_messages SET next_attempt_at = now() - interval '1 second' WHERE event_id = ANY(@ids) AND status = 0", connection);
        command.Parameters.AddWithValue("ids", eventIds);
        await command.ExecuteNonQueryAsync(Ct);
    }

    // -----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_change_in_identity_reaches_the_activity_log_in_the_audit_database()
    {
        var username = UniqueName("ada");
        var id = await CreateUserAsync(username);

        var summary = await IdentityDispatcher().DispatchOnceAsync(Ct);

        summary.Delivered.ShouldBeGreaterThanOrEqualTo(1);

        var entry = (await LogRowsAsync("User", id.ToString(CultureInfo.InvariantCulture))).ShouldHaveSingleItem();
        entry.ActivityType.ShouldBe(ActivityTypes.Create);
        entry.ModuleName.ShouldBe("Administration");
        entry.SectionName.ShouldBe("Basic");
        entry.SourceService.ShouldBe("identity");
        entry.Description.ShouldBe($"Created User '{username}'");
        entry.UserId.ShouldBe(1, "nobody was signed in, so the system identity is recorded");
        entry.Username.ShouldBe("system");
        entry.CreatedBy.ShouldBe(1, "the audit service itself appends rows as the system identity");
        entry.NewValues.ShouldNotBeNull().ShouldContain(username);
    }

    [Fact]
    public async Task Updates_and_deletes_follow_creates_with_old_and_new_values()
    {
        var id = await CreateUserAsync(UniqueName("grace"));

        await using (var scope = platform.Identity.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == id, Ct);
            user.ChangeDisplayName("Grace Hopper");
            await db.SaveChangesAsync(Ct);
        }

        await using (var scope = platform.Identity.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.Users.Remove(await db.Users.SingleAsync(u => u.Id == id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        await IdentityDispatcher().DispatchOnceAsync(Ct);

        var entries = await LogRowsAsync("User", id.ToString(CultureInfo.InvariantCulture));
        entries.Select(e => e.ActivityType).ShouldBe([ActivityTypes.Create, ActivityTypes.Update, ActivityTypes.Delete]);

        var update = entries[1];
        update.OldValues.ShouldNotBeNull().ShouldContain("Pipeline Test");
        update.NewValues.ShouldNotBeNull().ShouldContain("Grace Hopper");
        entries[2].OldValues.ShouldNotBeNull();
        entries[2].NewValues.ShouldBeNull();
    }

    [Fact]
    public async Task Redelivering_an_event_the_log_already_has_stores_nothing_twice()
    {
        var id = await CreateUserAsync(UniqueName("redeliver"));
        await IdentityDispatcher().DispatchOnceAsync(Ct);

        var queued = (await OutboxRowsForAsync("User", id)).ShouldHaveSingleItem();
        queued.Status.ShouldBe(OutboxStatus.Delivered);

        // Pretend the acknowledgement was lost: the message goes back to pending and is sent again.
        await using (var connection = new NpgsqlConnection(TestDatabases.MainOwner))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand("UPDATE identity.outbox_messages SET status = 0, processed_at = NULL, next_attempt_at = now() WHERE event_id = @id", connection);
            command.Parameters.AddWithValue("id", queued.EventId);
            await command.ExecuteNonQueryAsync(Ct);
        }

        var again = await IdentityDispatcher().DispatchOnceAsync(Ct);

        again.Delivered.ShouldBeGreaterThanOrEqualTo(1);
        (await CountLogRowsAsync(queued.EventId)).ShouldBe(1, "the audit service stores each event once");
        (await OutboxRowsForAsync("User", id)).Single().Status.ShouldBe(OutboxStatus.Delivered);
    }

    [Fact]
    public async Task While_the_audit_service_is_down_events_wait_and_none_is_lost_or_penalised()
    {
        platform.AuditOutage.Down = true;
        long[] ids;
        try
        {
            ids = [await CreateUserAsync(UniqueName("a")), await CreateUserAsync(UniqueName("b")), await CreateUserAsync(UniqueName("c"))];

            var summary = await IdentityDispatcher().DispatchOnceAsync(Ct);

            summary.Unavailable.ShouldBe(1);
            var waiting = await OutboxRowsForAsync("User", ids);
            waiting.Count.ShouldBe(3);
            waiting.ShouldAllBe(m => m.Status == OutboxStatus.Pending && m.Attempts == 0, "an outage is not the events' fault");

            foreach (var id in ids)
            {
                (await LogRowsAsync("User", id.ToString(CultureInfo.InvariantCulture))).ShouldBeEmpty();
            }
        }
        finally
        {
            platform.AuditOutage.Down = false;
        }

        var due = await OutboxRowsForAsync("User", ids);
        await MakeDueAsync([.. due.Select(m => m.EventId)]);

        await IdentityDispatcher().DispatchOnceAsync(Ct);

        foreach (var id in ids)
        {
            (await LogRowsAsync("User", id.ToString(CultureInfo.InvariantCulture))).ShouldHaveSingleItem("every event arrived once the audit service returned");
        }
    }

    [Fact]
    public async Task A_wrong_internal_key_is_treated_as_a_configuration_problem_not_as_a_rejected_event()
    {
        var options = platform.Identity.Services.GetRequiredService<IOptions<OutboxOptions>>().Value;
        var destination = options.Destinations[OutboxDestinations.Audit];
        var correctKey = destination.ApiKey;
        var id = await CreateUserAsync(UniqueName("badkey"));

        try
        {
            destination.ApiKey = "this-is-not-the-key-this-is-not-the-key";

            var summary = await IdentityDispatcher().DispatchOnceAsync(Ct);

            summary.Unavailable.ShouldBe(1);
            var queued = (await OutboxRowsForAsync("User", id)).Single();
            queued.Status.ShouldBe(OutboxStatus.Pending);
            queued.Attempts.ShouldBe(0, "being refused credentials says nothing about the event");
            (await LogRowsAsync("User", id.ToString(CultureInfo.InvariantCulture))).ShouldBeEmpty();
        }
        finally
        {
            destination.ApiKey = correctKey;
        }

        await MakeDueAsync((await OutboxRowsForAsync("User", id)).Single().EventId);
        await IdentityDispatcher().DispatchOnceAsync(Ct);

        (await LogRowsAsync("User", id.ToString(CultureInfo.InvariantCulture))).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_malformed_event_is_rejected_on_its_own_while_its_neighbours_are_delivered()
    {
        var goodId = await CreateUserAsync(UniqueName("good"));

        var poison = OutboxMessage.Create(Guid.NewGuid(), OutboxDestinations.Audit, OutboxMessageTypes.ActivityRecorded,
            """{ "eventId": "00000000-0000-0000-0000-00000000dead", "sourceService": "identity" }""", TimeProvider.System.GetUtcNow());

        await using (var scope = platform.Identity.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.Set<OutboxMessage>().Add(poison);
            await db.SaveChangesAsync(Ct);
        }

        try
        {
            var summary = await IdentityDispatcher().DispatchOnceAsync(Ct);

            summary.Rejected.ShouldBeGreaterThanOrEqualTo(1);
            (await LogRowsAsync("User", goodId.ToString(CultureInfo.InvariantCulture))).ShouldHaveSingleItem("the good event was not held back by the bad one");

            await using var reader = platform.Identity.Services.CreateAsyncScope();
            reader.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.HealthCheck);
            var stored = await reader.ServiceProvider.GetRequiredService<IdentityDbContext>().Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.EventId == poison.EventId, Ct);
            stored.Attempts.ShouldBe(1, "only the malformed event counts a rejection");
            stored.Status.ShouldBe(OutboxStatus.Pending);
            stored.LastError.ShouldNotBeNull().ShouldContain("malformed");
            stored.LastError.ShouldNotContain("System.");
        }
        finally
        {
            // A message nobody can deliver is retried by every later run until it is parked, and a parked message turns the health check
            // Degraded for everyone. This one only exists to be rejected.
            await OutboxResidue.DeleteAsync(poison.EventId);
        }
    }

    [Fact]
    public async Task Secrets_a_sender_includes_by_mistake_are_scrubbed_before_they_are_stored()
    {
        var eventId = Guid.NewGuid();
        var recordId = Random.Shared.NextInt64(10_000_000, 99_999_999).ToString(CultureInfo.InvariantCulture);
        var payload = JsonSerializer.Serialize(new
        {
            eventId,
            sourceService = "identity",
            occurredAt = TimeProvider.System.GetUtcNow(),
            activityType = ActivityTypes.Update,
            actionDescription = "Changed a user",
            entityName = "ScrubCheck",
            recordId,
            newValues = new { displayName = "Visible", passwordHash = "PBKDF2-hash-do-not-store", nested = new { refreshToken = "tok-do-not-store" } },
        }, Web);

        await using (var scope = platform.Identity.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.Set<OutboxMessage>().Add(OutboxMessage.Create(eventId, OutboxDestinations.Audit, OutboxMessageTypes.ActivityRecorded, payload, TimeProvider.System.GetUtcNow()));
            await db.SaveChangesAsync(Ct);
        }

        await IdentityDispatcher().DispatchOnceAsync(Ct);

        var stored = (await LogRowsAsync("ScrubCheck", recordId)).ShouldHaveSingleItem();
        var newValues = stored.NewValues.ShouldNotBeNull();
        newValues.ShouldContain("Visible");
        newValues.ShouldContain("[redacted]");
        newValues.ShouldNotContain("do-not-store");
    }

    [Fact]
    public async Task The_administration_service_delivers_its_explicit_events_the_same_way()
    {
        var marker = UniqueName("theme");

        await using (var scope = platform.Administration.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IActivityRecorder>().RecordAsync(
                new ActivityRecord(ActivityTypes.ModifySettings, $"Changed the default theme ({marker})", "Settings", "Basic", "ScrubCheckAdmin", marker),
                Ct);
        }

        var dispatcher = NewDispatcher<AdministrationDbContext>(platform.Administration.Services);
        (await dispatcher.DispatchOnceAsync(Ct)).Delivered.ShouldBeGreaterThanOrEqualTo(1);

        var entry = (await LogRowsAsync("ScrubCheckAdmin", marker)).ShouldHaveSingleItem();
        entry.SourceService.ShouldBe("administration");
        entry.ActivityType.ShouldBe(ActivityTypes.ModifySettings);
        entry.ModuleName.ShouldBe("Settings");
    }

    [Fact]
    public async Task The_financial_period_an_activity_is_about_travels_through_the_outbox_into_the_activity_log()
    {
        var about = UniqueName("december");
        var without = UniqueName("settings");
        var period = Random.Shared.NextInt64(10_000_000, 99_999_999);

        await using (var scope = platform.Administration.Services.CreateAsyncScope())
        {
            var recorder = scope.ServiceProvider.GetRequiredService<IActivityRecorder>();
            await recorder.RecordAsync(
                new ActivityRecord("ClosePeriod", $"Closed period ({about})", "Administration", "Basic", "PeriodCheck", about, CompanyId: 1, BranchId: 10, FinancialPeriodId: period),
                Ct);
            await recorder.RecordAsync(
                new ActivityRecord(ActivityTypes.ModifySettings, $"Changed a setting ({without})", "Settings", "Basic", "PeriodCheck", without),
                Ct);
        }

        await NewDispatcher<AdministrationDbContext>(platform.Administration.Services).DispatchOnceAsync(Ct);

        (await PeriodOfAsync("PeriodCheck", about)).ShouldBe(period);
        (await PeriodOfAsync("PeriodCheck", without)).ShouldBeNull("an entry that is not about a period carries none");
    }

    private static async Task<long?> PeriodOfAsync(string entityName, string recordId)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT financial_period_id FROM activity.activity_logs WHERE entity_name = @entity AND record_id = @record", connection);
        command.Parameters.AddWithValue("entity", entityName);
        command.Parameters.AddWithValue("record", recordId);
        return await command.ExecuteScalarAsync(Ct) is long id ? id : null;
    }
}
