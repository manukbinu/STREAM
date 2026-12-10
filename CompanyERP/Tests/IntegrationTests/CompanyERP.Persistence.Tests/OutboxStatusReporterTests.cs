using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts.Activity;
using CompanyERP.Persistence.Tests.Support;
using CompanyERP.SharedKernel.Organization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CompanyERP.Persistence.Tests;

/// <summary>
/// What a service tells the Audit service about its outbox, on the real database and with a scripted receiver: the numbers (only for the events on their way to the Audit
/// service), what it sends and where, when it sends it, and that a report that fails changes nothing about delivery.
/// </summary>
[Collection(PersistenceGroup.Name)]
public sealed class OutboxStatusReporterTests(PersistenceFixture fixture) : IAsyncLifetime
{
    private const string Key = "a-test-key-that-is-long-enough-to-be-accepted-1234";

    private readonly ScriptedReceiver _receiver = new();
    private string? _originalKey;
    private string? _originalUrl;

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync();
        var audit = fixture.Outbox.Destinations[OutboxDestinations.Audit];
        _originalKey = audit.ApiKey;
        _originalUrl = audit.BaseUrl;
        audit.ApiKey = Key;
        audit.BaseUrl = "http://localhost:7203";
    }

    public ValueTask DisposeAsync()
    {
        var audit = fixture.Outbox.Destinations[OutboxDestinations.Audit];
        audit.ApiKey = _originalKey;
        audit.BaseUrl = _originalUrl;
        fixture.Outbox.Destinations.Remove("elsewhere");
        _receiver.Dispose();
        return ValueTask.CompletedTask;
    }

    private OutboxStatusReporter<TestDbContext> NewReporter(TimeProvider? clock = null) => new(
        fixture.Services.GetRequiredService<IServiceScopeFactory>(),
        new ScriptedClients(_receiver),
        Options.Create(fixture.Outbox),
        new PersistenceSettings("tests"),
        clock ?? fixture.Time,
        NullLogger<OutboxStatusReporter<TestDbContext>>.Instance);

    private async Task QueueAsync(string destination, int count)
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.OutboxDispatcher));
        var db = PersistenceFixture.Db(scope);
        for (var index = 0; index < count; index++)
        {
            db.Set<OutboxMessage>().Add(OutboxMessage.Create(Guid.NewGuid(), destination, "test", "{}", fixture.Time.GetUtcNow()));
        }

        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Queues events the receiver refuses until they are parked, and gives the summary of the round that parked them.</summary>
    private async Task<DispatchSummary> ParkAsync(int count)
    {
        fixture.Transport.Behavior = (_, messages) => FakeOutboxTransport.RejectEverything("no", messages);
        await QueueAsync(OutboxDestinations.Audit, count);
        var dispatcher = fixture.NewDispatcher();

        var last = new DispatchSummary();
        for (var round = 0; round < fixture.Outbox.MaxRejections; round++)
        {
            last = await dispatcher.DispatchOnceAsync(Ct);
            fixture.Time.Advance(TimeSpan.FromMinutes(1));
        }

        fixture.Transport.Behavior = FakeOutboxTransport.DeliverEverything;
        return last;
    }

    // ---- The numbers -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_report_counts_what_waits_what_is_parked_how_old_the_oldest_is_and_when_something_was_last_delivered()
    {
        await ParkAsync(2);                                   // two parked (at the start of the test's clock, and a few minutes on)
        await QueueAsync(OutboxDestinations.Audit, 3);        // three waiting: now
        var delivered = fixture.Time.GetUtcNow();
        await fixture.NewDispatcher().DispatchOnceAsync(Ct);  // ... delivered
        await QueueAsync(OutboxDestinations.Audit, 4);        // four waiting, from this moment
        fixture.Time.Advance(TimeSpan.FromSeconds(95));

        var report = await NewReporter().ReadAsync(Ct);

        report.Service.ShouldBe("tests");
        report.Pending.ShouldBe(4);
        report.Parked.ShouldBe(2);
        report.OldestPendingSeconds.ShouldBe(95);
        report.LastDeliveredAt.ShouldBe(delivered);
        report.ReportedAt.ShouldBe(fixture.Time.GetUtcNow());
    }

    [Fact]
    public async Task An_empty_outbox_reports_nothing_waiting_and_no_delivery_known()
    {
        var report = await NewReporter().ReadAsync(Ct);

        report.Pending.ShouldBe(0);
        report.Parked.ShouldBe(0);
        report.OldestPendingSeconds.ShouldBe(0);
        report.LastDeliveredAt.ShouldBeNull();
    }

    [Fact]
    public async Task Only_the_events_on_their_way_to_the_audit_service_are_counted()
    {
        await QueueAsync(OutboxDestinations.Audit, 2);
        await QueueAsync("elsewhere", 5);

        var report = await NewReporter().ReadAsync(Ct);

        report.Pending.ShouldBe(2, "events for another destination say nothing about whether the log is complete");
    }

    // ---- What is sent ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_report_is_posted_to_the_audit_services_internal_endpoint_with_the_key_as_camel_case_json()
    {
        await QueueAsync(OutboxDestinations.Audit, 3);

        (await NewReporter().ReportIfDueAsync(Ct)).ShouldBeTrue();

        var request = _receiver.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Uri.AbsoluteUri.ShouldBe("http://localhost:7203/internal/v1/source-status");
        request.Key.ShouldBe(Key);

        using var body = JsonDocument.Parse(request.Body);
        body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["service", "pending", "parked", "oldestPendingSeconds", "lastDeliveredAt", "reportedAt"]);
        body.RootElement.GetProperty("service").GetString().ShouldBe("tests");
        body.RootElement.GetProperty("pending").GetInt32().ShouldBe(3);
        body.RootElement.GetProperty("lastDeliveredAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_audit_destination_is_not_configured_properly()
    {
        var audit = fixture.Outbox.Destinations[OutboxDestinations.Audit];
        audit.ApiKey = null;

        (await NewReporter().ReportIfDueAsync(Ct)).ShouldBeFalse();

        _receiver.Requests.ShouldBeEmpty();
    }

    // ---- When it is sent -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task It_reports_at_once_at_the_start_and_then_not_again_until_the_interval_is_over()
    {
        var reporter = NewReporter();

        (await reporter.ReportIfDueAsync(Ct)).ShouldBeTrue();
        fixture.Time.Advance(TimeSpan.FromSeconds(29));
        (await reporter.ReportIfDueAsync(Ct)).ShouldBeFalse("nothing was noted and the interval is not over");
        fixture.Time.Advance(TimeSpan.FromSeconds(1));
        (await reporter.ReportIfDueAsync(Ct)).ShouldBeTrue("thirty seconds: a silent service must be a service that is down");

        _receiver.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Something_parked_is_reported_within_seconds_not_at_the_end_of_the_interval()
    {
        var reporter = NewReporter();
        await reporter.ReportIfDueAsync(Ct);

        var summary = await ParkAsync(1);
        summary.Parked.ShouldBe(1);
        reporter.Observe(summary);

        (await reporter.ReportIfDueAsync(Ct)).ShouldBeTrue();
        JsonDocument.Parse(_receiver.Requests[^1].Body).RootElement.GetProperty("parked").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task A_round_that_went_well_costs_nothing_but_trouble_and_the_first_round_after_it_are_noted()
    {
        var reporter = NewReporter();
        var dispatcher = fixture.NewDispatcher();
        await reporter.ReportIfDueAsync(Ct);

        // An ordinary round: events are queued and delivered. Nothing to note, so the outbox is not even looked at.
        await QueueAsync(OutboxDestinations.Audit, 3);
        var ordinary = await dispatcher.DispatchOnceAsync(Ct);
        ordinary.Delivered.ShouldBe(3);
        reporter.Observe(ordinary);
        fixture.Time.Advance(TimeSpan.FromSeconds(5));
        (await reporter.ReportIfDueAsync(Ct)).ShouldBeFalse();

        // The receiver goes away and a backlog builds up: that is noted, and it is news.
        fixture.Transport.Behavior = (_, _) => DeliveryOutcome.Unavailable("away");
        await QueueAsync(OutboxDestinations.Audit, 20);
        var outage = await dispatcher.DispatchOnceAsync(Ct);
        outage.Unavailable.ShouldBe(1);
        reporter.Observe(outage);
        (await reporter.ReportIfDueAsync(Ct)).ShouldBeTrue();
        JsonDocument.Parse(_receiver.Requests[^1].Body).RootElement.GetProperty("pending").GetInt32().ShouldBe(20);

        // It comes back, and the first round that delivers says the backlog is gone.
        fixture.Transport.Behavior = FakeOutboxTransport.DeliverEverything;
        fixture.Time.Advance(TimeSpan.FromSeconds(5));
        var recovery = await dispatcher.DispatchOnceAsync(Ct);
        recovery.Delivered.ShouldBe(20);
        reporter.Observe(recovery);
        (await reporter.ReportIfDueAsync(Ct)).ShouldBeTrue();
        JsonDocument.Parse(_receiver.Requests[^1].Body).RootElement.GetProperty("pending").GetInt32().ShouldBe(0);

        // ... and the rounds after that are ordinary again.
        await QueueAsync(OutboxDestinations.Audit, 2);
        reporter.Observe(await dispatcher.DispatchOnceAsync(Ct));
        fixture.Time.Advance(TimeSpan.FromSeconds(5));
        (await reporter.ReportIfDueAsync(Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_change_that_is_not_material_is_not_reported_early()
    {
        var reporter = NewReporter();
        await QueueAsync(OutboxDestinations.Audit, 50);
        await reporter.ReportIfDueAsync(Ct);

        await QueueAsync(OutboxDestinations.Audit, 3);
        fixture.Transport.Behavior = (_, messages) => FakeOutboxTransport.RejectEverything("not yet", messages);
        var summary = await fixture.NewDispatcher().DispatchOnceAsync(Ct);
        summary.Rejected.ShouldBeGreaterThan(0);
        reporter.Observe(summary);
        fixture.Time.Advance(TimeSpan.FromSeconds(5));

        (await reporter.ReportIfDueAsync(Ct)).ShouldBeFalse("fifty-three waiting is hardly different from fifty");
        _receiver.Requests.Count.ShouldBe(1);
    }

    // ---- When it cannot be sent -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_receiver_that_is_away_makes_the_report_fail_quietly_and_it_is_tried_again_after_the_interval()
    {
        var reporter = NewReporter();
        _receiver.Down = true;

        (await reporter.ReportIfDueAsync(Ct)).ShouldBeFalse();
        fixture.Time.Advance(TimeSpan.FromSeconds(10));
        (await reporter.ReportIfDueAsync(Ct)).ShouldBeFalse("it does not hammer a receiver that is away");

        _receiver.Down = false;
        fixture.Time.Advance(TimeSpan.FromSeconds(20));
        (await reporter.ReportIfDueAsync(Ct)).ShouldBeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task A_receiver_that_refuses_the_report_is_not_an_error_for_the_sender(HttpStatusCode refusal)
    {
        _receiver.Answer = refusal;

        (await NewReporter().ReportIfDueAsync(Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_receiver_that_never_answers_is_given_up_on_and_does_not_hold_anything_up()
    {
        _receiver.NeverAnswers = true;
        fixture.Outbox.StatusTimeout = TimeSpan.FromMilliseconds(100);
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();

            (await NewReporter().ReportIfDueAsync(Ct)).ShouldBeFalse();

            clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        }
        finally
        {
            fixture.Outbox.StatusTimeout = TimeSpan.FromSeconds(5);
        }
    }

    [Fact]
    public async Task Failing_to_report_changes_nothing_about_delivery()
    {
        await QueueAsync(OutboxDestinations.Audit, 3);
        _receiver.Down = true;

        (await NewReporter().ReportIfDueAsync(Ct)).ShouldBeFalse();
        var summary = await fixture.NewDispatcher().DispatchOnceAsync(Ct);

        summary.Delivered.ShouldBe(3);
    }

    // ---- The service that runs it ---------------------------------------------------------------------------------------------

    private OutboxDispatcherService<TestDbContext> NewService(OutboxStatusReporter<TestDbContext> reporter) => new(
        fixture.NewDispatcher(),
        reporter,
        Options.Create(fixture.Outbox),
        TimeProvider.System,
        NullLogger<OutboxDispatcherService<TestDbContext>>.Instance);

    private static async Task<bool> EventuallyAsync(Func<Task<bool>> condition, TimeSpan limit)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < limit)
        {
            if (await condition())
            {
                return true;
            }

            await Task.Delay(20, Ct);
        }

        return false;
    }

    private async Task<int> PendingAsync()
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));
        return await PersistenceFixture.Db(scope).Set<OutboxMessage>().AsNoTracking().CountAsync(message => message.Status == OutboxStatus.Pending, Ct);
    }

    [Fact]
    public async Task The_running_service_delivers_and_reports_on_its_own_and_goes_on_reporting_while_idle()
    {
        var (poll, check, interval) = (fixture.Outbox.PollInterval, fixture.Outbox.StatusCheckInterval, fixture.Outbox.StatusReportInterval);
        fixture.Outbox.PollInterval = TimeSpan.FromMilliseconds(20);
        fixture.Outbox.StatusCheckInterval = TimeSpan.FromMilliseconds(20);
        fixture.Outbox.StatusReportInterval = TimeSpan.FromMilliseconds(150);
        using var service = NewService(NewReporter(TimeProvider.System));
        try
        {
            await QueueAsync(OutboxDestinations.Audit, 5);
            await service.StartAsync(Ct);

            (await EventuallyAsync(async () => await PendingAsync() == 0, TimeSpan.FromSeconds(10))).ShouldBeTrue("every event was delivered");
            (await EventuallyAsync(() => Task.FromResult(_receiver.Requests.Count >= 3), TimeSpan.FromSeconds(10))).ShouldBeTrue("it keeps saying how it stands, though nothing is waiting");
            JsonDocument.Parse(_receiver.Requests[^1].Body).RootElement.GetProperty("pending").GetInt32().ShouldBe(0);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
            (fixture.Outbox.PollInterval, fixture.Outbox.StatusCheckInterval, fixture.Outbox.StatusReportInterval) = (poll, check, interval);
        }
    }

    [Fact]
    public async Task A_report_that_hangs_never_holds_up_the_delivery_of_an_event()
    {
        var (poll, check, interval, timeout) = (fixture.Outbox.PollInterval, fixture.Outbox.StatusCheckInterval, fixture.Outbox.StatusReportInterval, fixture.Outbox.StatusTimeout);
        fixture.Outbox.PollInterval = TimeSpan.FromMilliseconds(20);
        fixture.Outbox.StatusCheckInterval = TimeSpan.FromMilliseconds(20);
        fixture.Outbox.StatusReportInterval = TimeSpan.FromMilliseconds(50);
        fixture.Outbox.StatusTimeout = TimeSpan.FromSeconds(30);
        _receiver.NeverAnswers = true;
        using var service = NewService(NewReporter(TimeProvider.System));
        try
        {
            await service.StartAsync(Ct);
            await Task.Delay(300, Ct); // the first report is under way, and will not come back

            await QueueAsync(OutboxDestinations.Audit, 5);
            var clock = System.Diagnostics.Stopwatch.StartNew();

            (await EventuallyAsync(async () => await PendingAsync() == 0, TimeSpan.FromSeconds(10))).ShouldBeTrue("delivery went on while the report was waiting for an answer");
            clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
            (fixture.Outbox.PollInterval, fixture.Outbox.StatusCheckInterval, fixture.Outbox.StatusReportInterval, fixture.Outbox.StatusTimeout) = (poll, check, interval, timeout);
        }
    }

    [Fact]
    public async Task A_service_that_is_switched_off_neither_delivers_nor_reports()
    {
        fixture.Outbox.Enabled = false;
        using var service = NewService(NewReporter(TimeProvider.System));
        try
        {
            await QueueAsync(OutboxDestinations.Audit, 2);
            await service.StartAsync(Ct);
            await Task.Delay(200, Ct);

            (await PendingAsync()).ShouldBe(2);
            _receiver.Requests.ShouldBeEmpty();
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
            fixture.Outbox.Enabled = true;
        }
    }

    // ---- The receiver ---------------------------------------------------------------------------------------------------------

    private sealed record Received(HttpMethod Method, Uri Uri, string? Key, string Body);

    /// <summary>A stand-in for the Audit service's internal endpoint that writes down what it was sent and answers as it is told.</summary>
    private sealed class ScriptedReceiver : HttpMessageHandler
    {
        private readonly List<Received> _requests = [];
        private readonly Lock _gate = new();

        public bool Down { get; set; }

        public bool NeverAnswers { get; set; }

        public HttpStatusCode Answer { get; set; } = HttpStatusCode.NoContent;

        public IReadOnlyList<Received> Requests
        {
            get
            {
                lock (_gate)
                {
                    return [.. _requests];
                }
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Down)
            {
                throw new HttpRequestException("Connection refused (scripted).");
            }

            if (NeverAnswers)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (_gate)
            {
                _requests.Add(new Received(request.Method, request.RequestUri!, request.Headers.TryGetValues("X-Internal-Api-Key", out var key) ? key.Single() : null, body));
            }

            return new HttpResponseMessage(Answer);
        }
    }

    private sealed class ScriptedClients(ScriptedReceiver receiver) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(receiver, disposeHandler: false);
    }
}
