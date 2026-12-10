using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// That no activity event is lost, however the Audit service behaves: it is away for a while (every event arrives once it is back, none twice, none given up on); it refuses an
/// event for good (the event is parked, noticed, and can be put back); and that somebody can tell, from the Activity Log itself, when a source is behind.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class DeliveryHardeningTests(PlatformFixture platform) : IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        platform.AuditOutage.Down = false;
        await platform.FlushOutboxesAsync();
    }

    public ValueTask DisposeAsync()
    {
        platform.AuditOutage.Down = false;
        return ValueTask.CompletedTask;
    }

    private static OutboxDispatcher<TContext> NewDispatcher<TContext>(IServiceProvider services)
        where TContext : CompanyERP.Common.Infrastructure.Persistence.ErpDbContext =>
        ActivatorUtilities.CreateInstance<OutboxDispatcher<TContext>>(services);

    private sealed record Queued(Guid EventId, string Status, int Attempts, string? LastError);

    /// <summary>What the Administration outbox holds for the Audit service that was made since the test began.</summary>
    private static async Task<List<Queued>> QueuedSinceAsync(DateTimeOffset since) =>
        [.. (await AdminDb.RowsAsync(
            "SELECT event_id, status, attempts, coalesce(last_error, '') FROM administration.outbox_messages WHERE destination = 'audit' AND created_at >= @since ORDER BY id",
            ("since", since))).Select(row => new Queued(Guid.Parse(row[0]), row[1], int.Parse(row[2], CultureInfo.InvariantCulture), row[3].Length == 0 ? null : row[3]))];

    private static async Task<long> CountInLogAsync(IEnumerable<Guid> eventIds)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM activity.activity_logs WHERE event_id = ANY(@ids)", connection);
        command.Parameters.AddWithValue("ids", eventIds.ToArray());
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<long> MaxCountOfOneEventAsync(IEnumerable<Guid> eventIds)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT coalesce(max(n), 0) FROM (SELECT count(*) AS n FROM activity.activity_logs WHERE event_id = ANY(@ids) GROUP BY source_service, event_id) counts", connection);
        command.Parameters.AddWithValue("ids", eventIds.ToArray());
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    // ---- The Audit service is away ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task While_the_audit_service_is_away_business_goes_on_and_every_event_arrives_once_it_is_back_none_twice_none_given_up_on()
    {
        var since = TimeProvider.System.GetUtcNow();
        var admin = await FinancialKit.FinancialManagerAsync(platform);
        var dispatcher = NewDispatcher<AdministrationDbContext>(platform.Administration.Services);

        // The Audit service is stopped, and people carry on working: a company, a branch, a year with its twelve periods, all of them opened.
        platform.AuditOutage.Down = true;
        JsonElement company;
        JsonElement year;
        try
        {
            company = await admin.MakeCompanyAsync();
            admin.UseCompany(company.Id());
            await admin.MakeBranchAsync(company.Id());
            year = await admin.MakeYearAsync(company.Id(), 2031);
            await admin.OpenEverythingAsync(company.Id(), year);

            // Nothing is delivered while it is away, and nobody notices: every round is one attempt to reach it, then it is left alone for a growing while.
            var attempt = await dispatcher.DispatchOnceAsync(Ct);
            attempt.Unavailable.ShouldBe(1);
            (await dispatcher.DispatchOnceAsync(Ct)).Paused.ShouldBe(1, "the destination is left alone while it backs off");

            var waiting = await QueuedSinceAsync(since);
            waiting.Count.ShouldBeGreaterThanOrEqualTo(28, "a company, a branch, a year, twelve periods and the opening of each of them made an event");
            waiting.ShouldAllBe(message => message.Status == "0" && message.Attempts == 0, "an outage is nobody's fault: nothing was counted against an event, none was parked");
            (await CountInLogAsync(waiting.Select(message => message.EventId))).ShouldBe(0);
        }
        finally
        {
            // It is started again.
            platform.AuditOutage.Down = false;
        }

        var events = (await QueuedSinceAsync(since)).Select(message => message.EventId).ToArray();

        // The backoff is real time; the test does not wait for it.
        await AdminDb.ExecuteAsync("UPDATE administration.outbox_messages SET next_attempt_at = now() - interval '1 second' WHERE destination = 'audit' AND created_at >= @since AND status = 0", ("since", since));
        var fresh = NewDispatcher<AdministrationDbContext>(platform.Administration.Services);
        while ((await fresh.DispatchOnceAsync(Ct)).Delivered > 0)
        {
        }

        // Every event is there, once.
        (await CountInLogAsync(events)).ShouldBe(events.Length, "every event arrived");
        (await MaxCountOfOneEventAsync(events)).ShouldBe(1, "and none is there twice");
        var delivered = await QueuedSinceAsync(since);
        delivered.ShouldAllBe(message => message.Status == "1" && message.Attempts == 0 && message.LastError == null, "delivered, with no attempt used up");

        // Delivering the same events again, because an acknowledgement was lost, stores nothing a second time.
        await AdminDb.ExecuteAsync("UPDATE administration.outbox_messages SET status = 0, processed_at = NULL, next_attempt_at = now() - interval '1 second' WHERE destination = 'audit' AND created_at >= @since", ("since", since));
        while ((await fresh.DispatchOnceAsync(Ct)).Delivered > 0)
        {
        }

        (await CountInLogAsync(events)).ShouldBe(events.Length);
        (await MaxCountOfOneEventAsync(events)).ShouldBe(1);
        (await QueuedSinceAsync(since)).ShouldAllBe(message => message.Status == "1");

        // And what the log says is what happened: the year's own entries are all there, in order, with the life cycle.
        var yearEntries = await AdminLog.OfRecordAsync("FinancialYear", year.Id());
        yearEntries.Select(entry => entry.Type).ShouldBe(["Create", "OpenFinancialYear"]);
    }

    [Fact]
    public async Task An_event_made_while_the_audit_service_is_away_keeps_the_time_it_happened_not_the_time_it_arrived()
    {
        var admin = await FinancialKit.FinancialManagerAsync(platform);
        platform.AuditOutage.Down = true;
        JsonElement company;
        var madeAt = TimeProvider.System.GetUtcNow();
        try
        {
            company = await admin.MakeCompanyAsync();
            await NewDispatcher<AdministrationDbContext>(platform.Administration.Services).DispatchOnceAsync(Ct);
        }
        finally
        {
            platform.AuditOutage.Down = false;
        }

        await Task.Delay(1500, Ct);
        await AdminDb.ExecuteAsync("UPDATE administration.outbox_messages SET next_attempt_at = now() - interval '1 second' WHERE destination = 'audit' AND status = 0");
        await platform.FlushOutboxesAsync();

        var entry = (await AdminLog.OfRecordAsync("Company", company.Id())).ShouldHaveSingleItem();
        entry.Type.ShouldBe("Create");

        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT activity_date_time, created_at FROM activity.activity_logs WHERE entity_name = 'Company' AND record_id = @id", connection);
        command.Parameters.AddWithValue("id", company.Id().ToString(CultureInfo.InvariantCulture));
        await using var reader = await command.ExecuteReaderAsync(Ct);
        (await reader.ReadAsync(Ct)).ShouldBeTrue();
        var happened = reader.GetFieldValue<DateTimeOffset>(0);
        var stored = reader.GetFieldValue<DateTimeOffset>(1);

        happened.ShouldBeGreaterThanOrEqualTo(madeAt.AddSeconds(-1));
        (stored - happened).ShouldBeGreaterThan(TimeSpan.FromSeconds(1), "it was stored later than it happened, and says when it happened");
    }

    // ---- The Audit service refuses an event for good -------------------------------------------------------------------

    private static async Task<Guid> QueuePoisonAsync(PlatformFixture platform)
    {
        var eventId = Guid.NewGuid();
        var payload = JsonSerializer.Serialize(new
        {
            eventId,
            sourceService = "identity",
            occurredAt = TimeProvider.System.GetUtcNow(),
            activityType = string.Empty,
            actionDescription = "refused until it is mended",
            entityName = "Poison",
            recordId = eventId.ToString("N"),
        }, JsonSerializerOptions.Web);

        await using var scope = platform.Identity.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Set<OutboxMessage>().Add(OutboxMessage.Create(eventId, OutboxDestinations.Audit, OutboxMessageTypes.ActivityRecorded, payload, TimeProvider.System.GetUtcNow()));
        await db.SaveChangesAsync(Ct);
        return eventId;
    }

    private static async Task<(string Status, int Attempts, string? LastError)> OutboxRowAsync(Guid eventId)
    {
        var row = (await AdminDb.RowsAsync("SELECT status, attempts, coalesce(last_error, '') FROM identity.outbox_messages WHERE event_id = @id", ("id", eventId))).Single();
        return (row[0], int.Parse(row[1], CultureInfo.InvariantCulture), row[2].Length == 0 ? null : row[2]);
    }

    private static Task MakeDueAsync(Guid eventId) =>
        AdminDb.ExecuteAsync("UPDATE identity.outbox_messages SET next_attempt_at = now() - interval '1 second' WHERE event_id = @id AND status = 0", ("id", eventId));

    private async Task<JsonElement> OutboxHealthAsync(string port)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/ready");
        request.Headers.Add(LocalPortStartupFilter.HeaderName, port);
        using var client = (port == "7201" ? platform.Identity.CreateClient() : platform.Administration.CreateClient());
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.ReadJsonAsync()).GetProperty("checks").EnumerateArray().Single(check => check.StringProperty("name") == "outbox");
    }

    private static async Task<HttpResponseMessage> RequeueAsync(IHttpClientFactoryLike service, string? key, string port)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, InternalRoutes.OutboxRequeue);
        request.Headers.Add(LocalPortStartupFilter.HeaderName, port);
        if (key is not null)
        {
            request.Headers.Add("X-Internal-Api-Key", key);
        }

        using var client = service.Create();
        return await client.SendAsync(request, Ct);
    }

    private interface IHttpClientFactoryLike
    {
        HttpClient Create();
    }

    private sealed class Clients(Func<HttpClient> create) : IHttpClientFactoryLike
    {
        public HttpClient Create() => create();
    }

    [Fact]
    public async Task An_event_the_audit_service_refuses_is_parked_after_the_allowed_rejections_noticed_and_put_back_once_mended_never_dropped()
    {
        var options = platform.Identity.Services.GetRequiredService<IOptions<OutboxOptions>>().Value;
        var allowed = options.MaxRejections;
        options.MaxRejections = 3;
        Guid poison = Guid.Empty;
        try
        {
            poison = await QueuePoisonAsync(platform);
            var dispatcher = NewDispatcher<IdentityDbContext>(platform.Identity.Services);

            // Refused again and again: each one counts, and with the last allowed one the event is parked.
            for (var rejection = 1; rejection <= 2; rejection++)
            {
                await MakeDueAsync(poison);
                (await dispatcher.DispatchOnceAsync(Ct)).Rejected.ShouldBeGreaterThanOrEqualTo(1);
                var row = await OutboxRowAsync(poison);
                row.Status.ShouldBe("0", "still waiting for another try");
                row.Attempts.ShouldBe(rejection);
                row.LastError.ShouldNotBeNull().ShouldContain("must not be empty", Case.Insensitive, "the receiver says what is wrong with the event, in words");
            }

            await MakeDueAsync(poison);
            (await dispatcher.DispatchOnceAsync(Ct)).Parked.ShouldBe(1);
            (await OutboxRowAsync(poison)).ShouldBe(("2", 3, (await OutboxRowAsync(poison)).LastError), "parked after three rejections");

            // It is not tried again by itself, however long it waits.
            await AdminDb.ExecuteAsync("UPDATE identity.outbox_messages SET next_attempt_at = now() - interval '1 day' WHERE event_id = @id", ("id", poison));
            (await dispatcher.DispatchOnceAsync(Ct)).Delivered.ShouldBe(0);
            (await OutboxRowAsync(poison)).Attempts.ShouldBe(3);
            (await CountInLogAsync([poison])).ShouldBe(0);

            // Somebody is told: the health of the service says so.
            var health = await OutboxHealthAsync("7201");
            health.StringProperty("status").ShouldBe("Degraded");
            health.StringProperty("description").ShouldNotBeNull().ShouldContain("parked");

            // The refused event is mended (whatever was wrong at the receiving end is put right), and the parked events are put back through the service's internal endpoint.
            await AdminDb.ExecuteAsync(
                "UPDATE identity.outbox_messages SET payload = jsonb_set(payload, '{activityType}', '\"SystemEvent\"') WHERE event_id = @id", ("id", poison));

            using (var withoutKey = await RequeueAsync(new Clients(platform.Identity.CreateClient), key: null, port: "7201"))
            {
                withoutKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            }

            using (var onThePublicPort = await RequeueAsync(new Clients(platform.Identity.CreateClient), ServiceFactory<IdentityApi>.InternalKey, port: "7101"))
            {
                onThePublicPort.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            }

            (await OutboxRowAsync(poison)).Status.ShouldBe("2", "nothing happened without the key");

            using var requeued = await RequeueAsync(new Clients(platform.Identity.CreateClient), ServiceFactory<IdentityApi>.InternalKey, port: "7201");
            requeued.StatusCode.ShouldBe(HttpStatusCode.OK);
            var answer = await requeued.ReadJsonAsync();
            answer.PropertyNames().ShouldBe(["requeued"]);
            answer.GetProperty("requeued").GetInt32().ShouldBeGreaterThanOrEqualTo(1);

            var back = await OutboxRowAsync(poison);
            back.Status.ShouldBe("0");
            back.Attempts.ShouldBe(0, "a fresh start");
            back.LastError.ShouldBeNull();

            // It is delivered now, and is in the log, once.
            (await dispatcher.DispatchOnceAsync(Ct)).Delivered.ShouldBeGreaterThanOrEqualTo(1);
            (await OutboxRowAsync(poison)).Status.ShouldBe("1");
            (await CountInLogAsync([poison])).ShouldBe(1);
            (await OutboxHealthAsync("7201")).StringProperty("status").ShouldBe("Healthy");
        }
        finally
        {
            options.MaxRejections = allowed;
            if (poison != Guid.Empty)
            {
                await OutboxResidue.DeleteAsync(poison);
            }
        }
    }

    [Fact]
    public async Task Putting_back_what_is_parked_when_nothing_is_parked_is_not_an_error_and_works_on_administration_too()
    {
        using var identity = await RequeueAsync(new Clients(platform.Identity.CreateClient), ServiceFactory<IdentityApi>.InternalKey, port: "7201");
        using var administration = await RequeueAsync(new Clients(platform.Administration.CreateClient), ServiceFactory<AdministrationApi>.InternalKey, port: "7202");

        identity.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await identity.ReadJsonAsync()).GetProperty("requeued").GetInt32().ShouldBe(0);
        administration.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await administration.ReadJsonAsync()).GetProperty("requeued").GetInt32().ShouldBe(0);

        using var noKey = await RequeueAsync(new Clients(platform.Administration.CreateClient), key: null, port: "7202");
        using var publicPort = await RequeueAsync(new Clients(platform.Administration.CreateClient), ServiceFactory<AdministrationApi>.InternalKey, port: "7102");
        noKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        publicPort.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_audit_service_has_no_outbox_and_so_no_requeue()
    {
        using var response = await AuditProbe.InternalAsync(platform, HttpMethod.Post, InternalRoutes.OutboxRequeue);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---- Telling that a source is behind ---------------------------------------------------------------------------------

    private async Task<HttpResponseMessage> ReportAsync(object body, string? key = ServiceFactory<AuditApi>.InternalKey, string port = "7203") =>
        await AuditProbe.InternalAsync(platform, HttpMethod.Post, InternalRoutes.SourceStatus, body, key, port);

    private static object Report(string service, int pending = 0, int parked = 0, long oldest = 0, DateTimeOffset? lastDelivered = null) =>
        new { service, pending, parked, oldestPendingSeconds = oldest, lastDeliveredAt = lastDelivered, reportedAt = TimeProvider.System.GetUtcNow() };

    private async Task<JsonElement> SourceAsync(string service, string? token = null)
    {
        token ??= (await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View)).Token;
        var sources = await AuditProbe.ReadAsync(platform, $"{AuditProbe.BasePath}/sources", token);
        sources.ValueKind.ShouldBe(JsonValueKind.Array);
        return sources.EnumerateArray().Single(source => source.StringProperty("service") == service);
    }

    [Fact]
    public async Task A_status_report_needs_the_internal_key_and_the_internal_port()
    {
        using var noKey = await ReportAsync(Report("gateway"), key: null);
        using var wrongKey = await ReportAsync(Report("gateway"), key: "not-the-key-not-the-key-not-the-key-xx");
        using var publicPort = await ReportAsync(Report("gateway"), port: "7103");

        noKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        wrongKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        publicPort.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("nobody-knows-this-service", 0, 0, 0)]
    [InlineData("", 0, 0, 0)]
    [InlineData("gateway", -1, 0, 0)]
    [InlineData("gateway", 0, -1, 0)]
    [InlineData("gateway", 0, 0, -1)]
    public async Task A_report_that_makes_no_sense_is_a_400_and_changes_nothing(string service, int pending, int parked, long oldest)
    {
        var before = (await SourceRowsAsync()).Length;

        using var response = await ReportAsync(Report(service, pending, parked, oldest));

        await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        (await SourceRowsAsync()).Length.ShouldBe(before);
    }

    private static async Task<string[][]> SourceRowsAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT service, pending::text, parked::text, oldest_pending_seconds::text FROM activity.source_statuses ORDER BY service", connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var rows = new List<string[]>();
        while (await reader.ReadAsync(Ct))
        {
            rows.Add([reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)]);
        }

        return [.. rows];
    }

    [Fact]
    public async Task The_latest_report_of_a_service_replaces_the_one_before_and_a_service_has_one_row()
    {
        var delivered = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);

        (await ReportAsync(Report("gateway", pending: 7, parked: 0, oldest: 40, lastDelivered: delivered))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var first = await SourceAsync("gateway");
        first.PropertyNames().ShouldBe(["service", "pending", "parked", "oldestPendingSeconds", "lastEventAt", "reportedAt", "behind"]);
        first.GetProperty("pending").GetInt32().ShouldBe(7);
        first.GetProperty("oldestPendingSeconds").GetInt64().ShouldBe(40);

        (await ReportAsync(Report("gateway", pending: 0, parked: 0, oldest: 0))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ReportAsync(Report("gateway", pending: 2, parked: 0, oldest: 3))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var latest = await SourceAsync("gateway");
        latest.GetProperty("pending").GetInt32().ShouldBe(2);
        latest.GetProperty("oldestPendingSeconds").GetInt64().ShouldBe(3);
        (await SourceRowsAsync()).Count(row => row[0] == "gateway").ShouldBe(1);

        // The time kept is when it arrived, by the Audit service's own clock, whatever the sender's clock said.
        var skewed = new { service = "gateway", pending = 0, parked = 0, oldestPendingSeconds = 0, lastDeliveredAt = (DateTimeOffset?)null, reportedAt = new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero) };
        (await ReportAsync(skewed)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var reportedAt = DateTimeOffset.Parse((await SourceAsync("gateway")).StringProperty("reportedAt")!, CultureInfo.InvariantCulture);
        (TimeProvider.System.GetUtcNow() - reportedAt).ShouldBeLessThan(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task A_source_is_behind_when_something_is_parked_or_an_event_has_waited_over_five_minutes_or_it_has_gone_quiet()
    {
        // The gateway sends no events of its own; the test gives it one, so that its silence counts.
        await AuditProbe.IngestAsync(platform, new ProbeEntry { SourceService = "gateway", EntityName = AuditProbe.NewEntity(), OccurredAt = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero) });

        await ReportAsync(Report("gateway", pending: 3, parked: 0, oldest: 12));
        var fine = await SourceAsync("gateway");
        fine.GetProperty("behind").GetBoolean().ShouldBeFalse();
        fine.GetProperty("lastEventAt").ValueKind.ShouldBe(JsonValueKind.String);

        await ReportAsync(Report("gateway", pending: 3, parked: 1, oldest: 12));
        (await SourceAsync("gateway")).GetProperty("behind").GetBoolean().ShouldBeTrue("an event is parked");

        await ReportAsync(Report("gateway", pending: 3, parked: 0, oldest: 300));
        (await SourceAsync("gateway")).GetProperty("behind").GetBoolean().ShouldBeFalse("five minutes exactly is not over five minutes");

        await ReportAsync(Report("gateway", pending: 3, parked: 0, oldest: 301));
        (await SourceAsync("gateway")).GetProperty("behind").GetBoolean().ShouldBeTrue("an event has waited more than five minutes");

        // It reports fine again and is fine again ...
        await ReportAsync(Report("gateway", pending: 0, parked: 0, oldest: 0));
        (await SourceAsync("gateway")).GetProperty("behind").GetBoolean().ShouldBeFalse();

        // ... and then says nothing for four minutes (the time its last report arrived, moved back).
        await using (var connection = new NpgsqlConnection(TestDatabases.ActivityOwner))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand("UPDATE activity.source_statuses SET reported_at = now() - interval '4 minutes' WHERE service = 'gateway'", connection);
            await command.ExecuteNonQueryAsync(Ct);
        }

        var silent = await SourceAsync("gateway");
        silent.GetProperty("behind").GetBoolean().ShouldBeTrue("a source with events in the log that has gone quiet is a source that is down or cannot get through");
        silent.GetProperty("pending").GetInt32().ShouldBe(0, "what it last said is shown as it was said");

        await ReportAsync(Report("gateway"));
        (await SourceAsync("gateway")).GetProperty("behind").GetBoolean().ShouldBeFalse("it is heard from again");
    }

    [Fact]
    public async Task A_source_with_no_events_in_the_log_is_not_called_silent()
    {
        // Nobody has made an event in the name of the audit service itself: the log holds none from it.
        await ReportAsync(Report("audit"));
        await using (var connection = new NpgsqlConnection(TestDatabases.ActivityOwner))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand("UPDATE activity.source_statuses SET reported_at = now() - interval '2 hours' WHERE service = 'audit'", connection);
            await command.ExecuteNonQueryAsync(Ct);
        }

        var source = await SourceAsync("audit");

        source.GetProperty("lastEventAt").ValueKind.ShouldBe(JsonValueKind.Null);
        source.GetProperty("behind").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task The_real_reporter_of_a_service_tells_the_audit_service_what_waits_while_it_is_away_and_that_it_is_gone_once_delivered()
    {
        var admin = await FinancialKit.FinancialManagerAsync(platform);
        var reporter = ActivatorUtilities.CreateInstance<OutboxStatusReporter<AdministrationDbContext>>(platform.Administration.Services);
        var dispatcher = NewDispatcher<AdministrationDbContext>(platform.Administration.Services);

        // The Audit service is away: events wait, the report cannot be made, and nothing about the service's work changes.
        platform.AuditOutage.Down = true;
        try
        {
            await admin.MakeCompanyAsync();
            await admin.MakeCompanyAsync();
            reporter.Observe(await dispatcher.DispatchOnceAsync(Ct));
            (await reporter.ReportIfDueAsync(Ct)).ShouldBeFalse("it could not be sent, and that is all that happened");
        }
        finally
        {
            platform.AuditOutage.Down = false;
        }

        var waiting = await reporter.ReadAsync(Ct);
        waiting.Pending.ShouldBeGreaterThanOrEqualTo(2);

        // Back again: the next report says what waits.
        (await reporter.ReportIfDueAsync(Ct)).ShouldBeFalse("a report that failed is tried again at the end of the interval, not at once");
        var restarted = ActivatorUtilities.CreateInstance<OutboxStatusReporter<AdministrationDbContext>>(platform.Administration.Services);
        (await restarted.ReportIfDueAsync(Ct)).ShouldBeTrue("a service that starts reports at once");

        var said = await SourceAsync("administration");
        said.GetProperty("pending").GetInt32().ShouldBeGreaterThanOrEqualTo(2);
        said.GetProperty("parked").GetInt32().ShouldBe(0);
        said.GetProperty("behind").GetBoolean().ShouldBeFalse("a backlog of a few seconds is a queue, not a delay");

        // Everything is delivered (the wait the dispatcher gave the Audit service while it was away is not waited for); the service says so, and the source is fine.
        await AdminDb.ExecuteAsync("UPDATE administration.outbox_messages SET next_attempt_at = now() - interval '1 second' WHERE status = 0 AND destination = 'audit'");
        await platform.FlushOutboxesAsync();
        var drained = ActivatorUtilities.CreateInstance<OutboxStatusReporter<AdministrationDbContext>>(platform.Administration.Services);
        (await drained.ReportIfDueAsync(Ct)).ShouldBeTrue();

        var after = await SourceAsync("administration");
        after.GetProperty("pending").GetInt32().ShouldBe(0);
        after.GetProperty("lastEventAt").ValueKind.ShouldBe(JsonValueKind.String);
        after.GetProperty("behind").GetBoolean().ShouldBeFalse();
    }
}
