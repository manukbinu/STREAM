using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts.Activity;
using CompanyERP.Persistence.Tests.Support;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CompanyERP.Persistence.Tests;

/// <summary>
/// The delivery rules, with a scripted destination and a controllable clock: an outage never counts against a message, a rejection
/// does, nothing is dropped, and two dispatchers never send the same message twice.
/// </summary>
[Collection(PersistenceGroup.Name)]
public sealed class OutboxDispatcherTests(PersistenceFixture fixture) : IAsyncLifetime
{
    public ValueTask InitializeAsync() => new(fixture.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<Guid[]> QueueAsync(int count)
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.OutboxDispatcher));
        var db = PersistenceFixture.Db(scope);

        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            var id = Guid.NewGuid();
            ids.Add(id);
            db.Set<OutboxMessage>().Add(OutboxMessage.Create(id, OutboxDestinations.Audit, "test", "{}", fixture.Time.GetUtcNow()));
        }

        await db.SaveChangesAsync(Ct);
        return [.. ids];
    }

    private async Task<List<OutboxMessage>> RowsAsync()
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));
        return await PersistenceFixture.Db(scope).Set<OutboxMessage>().AsNoTracking().OrderBy(m => m.Id).ToListAsync(Ct);
    }

    private static DeliveryOutcome Unavailable(string destination, IReadOnlyList<OutboxMessage> messages) =>
        DeliveryOutcome.Unavailable("connection refused");

    // ---- Happy path -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pending_messages_are_delivered_once_and_marked_delivered()
    {
        await QueueAsync(3);
        var dispatcher = fixture.NewDispatcher();

        var summary = await dispatcher.DispatchOnceAsync(Ct);
        await dispatcher.DispatchOnceAsync(Ct);

        summary.Delivered.ShouldBe(3);
        fixture.Transport.EventsSeen.ShouldBe(3, "a delivered message is never sent again");
        (await RowsAsync()).ShouldAllBe(m => m.Status == OutboxStatus.Delivered && m.ProcessedAt == PersistenceFixture.Start && m.Attempts == 0);
    }

    [Fact]
    public async Task Nothing_is_sent_when_nothing_is_waiting()
    {
        var summary = await fixture.NewDispatcher().DispatchOnceAsync(Ct);

        summary.Delivered.ShouldBe(0);
        fixture.Transport.Calls.ShouldBeEmpty();
    }

    // ---- The destination is down -------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_unreachable_destination_pauses_with_growing_backoff_and_does_not_count_attempts()
    {
        await QueueAsync(2);
        fixture.Transport.Behavior = Unavailable;
        var dispatcher = fixture.NewDispatcher();

        var first = await dispatcher.DispatchOnceAsync(Ct);
        first.Unavailable.ShouldBe(1);
        (await RowsAsync()).ShouldAllBe(m => m.Status == OutboxStatus.Pending && m.Attempts == 0 && m.NextAttemptAt == PersistenceFixture.Start.AddSeconds(2));

        var paused = await dispatcher.DispatchOnceAsync(Ct);
        paused.Paused.ShouldBe(1);
        fixture.Transport.Calls.Count.ShouldBe(1, "while paused the destination is left alone");

        fixture.Time.Advance(TimeSpan.FromSeconds(3));
        await dispatcher.DispatchOnceAsync(Ct);
        fixture.Transport.Calls.Count.ShouldBe(2);
        (await RowsAsync()).ShouldAllBe(m => m.NextAttemptAt == PersistenceFixture.Start.AddSeconds(3 + 4), "the second failure backs off for 4 seconds");
    }

    [Fact]
    public async Task A_long_outage_never_parks_valid_messages_and_the_pause_is_capped()
    {
        await QueueAsync(2);
        fixture.Transport.Behavior = Unavailable;
        var dispatcher = fixture.NewDispatcher();

        for (var round = 0; round < 12; round++)
        {
            await dispatcher.DispatchOnceAsync(Ct);
            var rows = await RowsAsync();
            (rows[0].NextAttemptAt - fixture.Time.GetUtcNow()).ShouldBeLessThanOrEqualTo(TimeSpan.FromSeconds(60));
            fixture.Time.Advance(TimeSpan.FromSeconds(61));
        }

        (await RowsAsync()).ShouldAllBe(m => m.Status == OutboxStatus.Pending && m.Attempts == 0, "an outage is not the messages' fault");

        // ... and when the destination comes back, everything is delivered.
        fixture.Transport.Behavior = FakeOutboxTransport.DeliverEverything;
        (await dispatcher.DispatchOnceAsync(Ct)).Delivered.ShouldBe(2);
    }

    [Fact]
    public async Task A_crash_mid_delivery_only_delays_the_message_by_the_lease()
    {
        await QueueAsync(1);
        fixture.Transport.Behavior = (_, _) => throw new InvalidOperationException("the process died");
        var dispatcher = fixture.NewDispatcher();

        await Should.ThrowAsync<InvalidOperationException>(() => dispatcher.DispatchOnceAsync(Ct));

        var claimed = (await RowsAsync()).ShouldHaveSingleItem();
        claimed.Status.ShouldBe(OutboxStatus.Pending);
        claimed.NextAttemptAt.ShouldBe(PersistenceFixture.Start.AddMinutes(1), "claimed with a one-minute lease");

        fixture.Transport.Behavior = FakeOutboxTransport.DeliverEverything;
        fixture.Transport.Calls.Count.ShouldBe(1);

        (await dispatcher.DispatchOnceAsync(Ct)).Delivered.ShouldBe(0); // still leased: not retried yet

        fixture.Time.Advance(TimeSpan.FromSeconds(61));
        (await dispatcher.DispatchOnceAsync(Ct)).Delivered.ShouldBe(1);
    }

    // ---- The destination is unhappy with a message -------------------------------------------------------------------------

    [Fact]
    public async Task A_message_rejected_repeatedly_is_parked_not_dropped_and_not_retried()
    {
        var ids = await QueueAsync(1);
        fixture.Transport.Behavior = (_, messages) => FakeOutboxTransport.RejectEverything("payload is invalid", messages);
        var dispatcher = fixture.NewDispatcher();

        (await dispatcher.DispatchOnceAsync(Ct)).Rejected.ShouldBe(1);
        (await RowsAsync()).Single().Attempts.ShouldBe(1);

        fixture.Time.Advance(TimeSpan.FromSeconds(11));
        (await dispatcher.DispatchOnceAsync(Ct)).Rejected.ShouldBe(1);

        fixture.Time.Advance(TimeSpan.FromSeconds(21));
        var last = await dispatcher.DispatchOnceAsync(Ct);
        last.Parked.ShouldBe(1);

        var parked = (await RowsAsync()).Single();
        parked.EventId.ShouldBe(ids[0]);
        parked.Status.ShouldBe(OutboxStatus.Parked);
        parked.Attempts.ShouldBe(3);
        parked.LastError.ShouldBe("payload is invalid");

        var calls = fixture.Transport.Calls.Count;
        fixture.Time.Advance(TimeSpan.FromDays(1));
        await dispatcher.DispatchOnceAsync(Ct);
        fixture.Transport.Calls.Count.ShouldBe(calls, "a parked message is no longer retried automatically");
    }

    [Fact]
    public async Task A_parked_message_can_be_put_back_in_the_queue()
    {
        await QueueAsync(1);
        fixture.Transport.Behavior = (_, messages) => FakeOutboxTransport.RejectEverything("bug on the receiving side", messages);
        var dispatcher = fixture.NewDispatcher();

        for (var round = 0; round < 3; round++)
        {
            await dispatcher.DispatchOnceAsync(Ct);
            fixture.Time.Advance(TimeSpan.FromMinutes(5));
        }

        (await RowsAsync()).Single().Status.ShouldBe(OutboxStatus.Parked);

        fixture.Transport.Behavior = FakeOutboxTransport.DeliverEverything; // the bug is fixed
        (await dispatcher.RequeueParkedAsync(Ct)).ShouldBe(1);
        (await dispatcher.DispatchOnceAsync(Ct)).Delivered.ShouldBe(1);

        var row = (await RowsAsync()).Single();
        row.Status.ShouldBe(OutboxStatus.Delivered);
        row.Attempts.ShouldBe(0);
    }

    [Fact]
    public async Task In_a_mixed_batch_only_the_rejected_message_counts_against_itself()
    {
        var ids = await QueueAsync(3);
        fixture.Transport.Behavior = (_, messages) => DeliveryOutcome.Completed(messages.ToDictionary(
            m => m.EventId,
            m => m.EventId == ids[1]
                ? new MessageOutcome(MessageDisposition.Rejected, "bad")
                : new MessageOutcome(MessageDisposition.Delivered)));

        var summary = await fixture.NewDispatcher().DispatchOnceAsync(Ct);

        summary.Delivered.ShouldBe(2);
        summary.Rejected.ShouldBe(1);

        var rows = (await RowsAsync()).ToDictionary(m => m.EventId);
        rows[ids[0]].Status.ShouldBe(OutboxStatus.Delivered);
        rows[ids[2]].Status.ShouldBe(OutboxStatus.Delivered);
        rows[ids[1]].Status.ShouldBe(OutboxStatus.Pending);
        rows[ids[1]].Attempts.ShouldBe(1);
    }

    [Fact]
    public async Task A_message_the_destination_gave_no_verdict_for_is_retried_later_without_penalty()
    {
        var ids = await QueueAsync(2);
        fixture.Transport.Behavior = (_, messages) => DeliveryOutcome.Completed(
            messages.Where(m => m.EventId == ids[0]).ToDictionary(m => m.EventId, _ => new MessageOutcome(MessageDisposition.Delivered)));

        await fixture.NewDispatcher().DispatchOnceAsync(Ct);

        var silent = (await RowsAsync()).Single(m => m.EventId == ids[1]);
        silent.Status.ShouldBe(OutboxStatus.Pending);
        silent.Attempts.ShouldBe(0);
        silent.NextAttemptAt.ShouldBeGreaterThan(PersistenceFixture.Start);
    }

    // ---- Several instances -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Two_dispatchers_running_at_once_never_send_the_same_message_twice()
    {
        await QueueAsync(20);
        var one = fixture.NewDispatcher();
        var two = fixture.NewDispatcher();

        await Task.WhenAll(one.DispatchOnceAsync(Ct), two.DispatchOnceAsync(Ct));
        await Task.WhenAll(one.DispatchOnceAsync(Ct), two.DispatchOnceAsync(Ct));

        var sent = fixture.Transport.Calls.SelectMany(call => call).ToList();
        sent.Distinct().Count().ShouldBe(sent.Count, "every message was handed to the destination by exactly one dispatcher");
        sent.Count.ShouldBe(20);
        (await RowsAsync()).ShouldAllBe(m => m.Status == OutboxStatus.Delivered);
    }

    // ---- Housekeeping and health -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Delivered_messages_are_purged_after_the_retention_period_and_nothing_else()
    {
        var dispatcher = fixture.NewDispatcher();

        await QueueAsync(1);
        await dispatcher.DispatchOnceAsync(Ct); // delivered at Start
        fixture.Time.Advance(TimeSpan.FromDays(10));
        await QueueAsync(1);
        await dispatcher.DispatchOnceAsync(Ct); // delivered 10 days later
        fixture.Time.Advance(TimeSpan.FromDays(5));

        await QueueAsync(1); // still pending

        fixture.Transport.Behavior = (_, messages) => FakeOutboxTransport.RejectEverything("no", messages);
        await QueueAsync(1);
        fixture.Transport.Behavior = FakeOutboxTransport.DeliverEverything;

        var purged = await dispatcher.PurgeDeliveredAsync(Ct);

        purged.ShouldBe(1, "only the message delivered 15 days ago is past the 14-day retention");
        (await RowsAsync()).Count.ShouldBe(3);
    }

    private OutboxHealthCheck<TestDbContext> HealthCheck() =>
        new(fixture.Services.GetRequiredService<IServiceScopeFactory>(), Options.Create(fixture.Outbox), fixture.Time);

    private Task<HealthCheckResult> CheckAsync() => HealthCheck().CheckHealthAsync(new HealthCheckContext(), Ct);

    [Fact]
    public async Task Health_is_healthy_with_an_empty_or_current_queue()
    {
        (await CheckAsync()).Status.ShouldBe(HealthStatus.Healthy);

        await QueueAsync(2);
        var result = await CheckAsync();

        result.Status.ShouldBe(HealthStatus.Healthy);
        result.Data["pending"].ShouldBe(2);
    }

    [Fact]
    public async Task Health_is_degraded_when_the_oldest_undelivered_event_is_lagging()
    {
        await QueueAsync(1);
        fixture.Time.Advance(TimeSpan.FromMinutes(6));

        var result = await CheckAsync();

        result.Status.ShouldBe(HealthStatus.Degraded);
        result.Description!.ShouldContain("minute");
        ((int)result.Data["oldestPendingSeconds"]).ShouldBeGreaterThanOrEqualTo(360);
    }

    [Fact]
    public async Task Health_is_degraded_while_any_event_is_parked()
    {
        await QueueAsync(1);
        fixture.Transport.Behavior = (_, messages) => FakeOutboxTransport.RejectEverything("no", messages);
        var dispatcher = fixture.NewDispatcher();
        for (var round = 0; round < 3; round++)
        {
            await dispatcher.DispatchOnceAsync(Ct);
            fixture.Time.Advance(TimeSpan.FromMinutes(1));
        }

        var result = await CheckAsync();

        result.Status.ShouldBe(HealthStatus.Degraded);
        result.Data["parked"].ShouldBe(1);
        result.Description!.ShouldContain("parked");
    }
}
