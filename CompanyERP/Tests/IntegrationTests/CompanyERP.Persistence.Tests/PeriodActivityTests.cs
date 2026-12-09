using System.Text.Json;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;
using CompanyERP.Persistence.Tests.Support;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Persistence.Tests;

/// <summary>
/// The activity log and the financial period: an entry carries the period of the record it is about and nothing else, and a status that an
/// entity changes by itself (Close, Lock, Reopen) is one named entry, written in the same save, never twice and never missing.
/// </summary>
[Collection(PersistenceGroup.Name)]
public sealed class PeriodActivityTests(PersistenceFixture fixture) : IAsyncLifetime
{
    private const long Period = 100;

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync();
        await fixture.AddBranchesAsync((1, 10));
        await fixture.AddPeriodAsync(1, Period);
        await fixture.ClearOutboxAsync(); // seeding queued events of its own
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<List<ActivityEvent>> EventsAsync()
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));
        var rows = await PersistenceFixture.Db(scope).Set<OutboxMessage>().AsNoTracking().OrderBy(m => m.Id).ToListAsync(Ct);
        return [.. rows.Select(row => JsonSerializer.Deserialize<ActivityEvent>(row.Payload, ActivityJson.Options)!)];
    }

    private AsyncServiceScope Working() => fixture.NewScope(org => org.SetScoped(1, 10, Period, BranchAccess.All));

    private async Task InPeriodAsync(Func<TestDbContext, Task> change)
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var db = PersistenceFixture.Db(scope);
        await change(db);
        await db.SaveChangesAsync(Ct);
    }

    private static string Text(JsonElement? values, string property) => values!.Value.GetProperty(property).GetString()!;

    [Fact]
    public async Task A_transaction_names_its_branch_and_its_period_in_the_event()
    {
        await using (var scope = Working())
        {
            var db = PersistenceFixture.Db(scope);
            db.Receipts.Add(new Receipt { Date = new DateOnly(2026, 12, 15), Amount = 10m });
            await db.SaveChangesAsync(Ct);
        }

        var created = (await EventsAsync()).ShouldHaveSingleItem();
        created.ActivityType.ShouldBe(ActivityTypes.Create);
        created.EntityName.ShouldBe(nameof(Receipt));
        created.CompanyId.ShouldBe(1);
        created.BranchId.ShouldBe(10);
        created.FinancialPeriodId.ShouldBe(Period);
    }

    [Fact]
    public async Task What_belongs_to_no_period_carries_none_even_while_a_period_is_selected()
    {
        await using (var scope = Working())
        {
            var db = PersistenceFixture.Db(scope);
            db.Customers.Add(new Customer { Name = "Ada" });
            db.Tickets.Add(new Ticket { Subject = "printer" });
            await db.SaveChangesAsync(Ct);
        }

        var events = await EventsAsync();

        events.Count.ShouldBe(2);
        events.ShouldAllBe(e => e.FinancialPeriodId == null, "'changed while December was selected' would mislead: a customer or a ticket is not December's");
        events.Single(e => e.EntityName == nameof(Ticket)).BranchId.ShouldBe(10);
    }

    [Fact]
    public async Task Closing_a_period_writes_one_named_entry_and_no_generic_update()
    {
        await InPeriodAsync(async db => (await db.Periods.SingleAsync(p => p.Id == Period, Ct)).Close());

        var entry = (await EventsAsync()).ShouldHaveSingleItem("one action, one entry");
        entry.ActivityType.ShouldBe("ClosePeriod");
        entry.EntityName.ShouldBe(nameof(TestFinancialPeriod));
        entry.RecordId.ShouldBe(Period.ToString(System.Globalization.CultureInfo.InvariantCulture));
        entry.ActionDescription.ShouldBe("Closed period 'Period 100'");
        entry.FinancialPeriodId.ShouldBe(Period, "the entry is about the period");
        entry.CompanyId.ShouldBe(1);
        Text(entry.OldValues, "status").ShouldBe("Open");
        Text(entry.NewValues, "status").ShouldBe("Closed");
        Text(entry.AdditionalMetadata, "label").ShouldBe("Period 100");
        entry.ModuleName.ShouldBe("Testing");
    }

    [Fact]
    public async Task Changing_a_name_and_the_status_together_gives_an_update_without_the_status_and_the_named_entry()
    {
        await InPeriodAsync(async db =>
        {
            var period = await db.Periods.SingleAsync(p => p.Id == Period, Ct);
            period.Name = "December 2026";
            period.Lock();
        });

        var events = await EventsAsync();

        events.Count.ShouldBe(2);
        var update = events.Single(e => e.ActivityType == ActivityTypes.Update);
        Text(update.NewValues, "name").ShouldBe("December 2026");
        update.NewValues!.Value.TryGetProperty("status", out _).ShouldBeFalse("the status is recorded by its own activity, not twice");
        events.Single(e => e.ActivityType == "LockPeriod").FinancialPeriodId.ShouldBe(Period);
    }

    [Fact]
    public async Task A_reopening_keeps_its_reason_with_the_entry()
    {
        await InPeriodAsync(async db => (await db.Periods.SingleAsync(p => p.Id == Period, Ct)).Close());
        await fixture.ClearOutboxAsync();

        await InPeriodAsync(async db => (await db.Periods.SingleAsync(p => p.Id == Period, Ct)).Reopen("the auditor asked for a correction"));

        var entry = (await EventsAsync()).ShouldHaveSingleItem();
        entry.ActivityType.ShouldBe("ReopenPeriod");
        Text(entry.OldValues, "status").ShouldBe("Closed");
        Text(entry.NewValues, "status").ShouldBe("Open");
        Text(entry.AdditionalMetadata, "reason").ShouldBe("the auditor asked for a correction");
        Text(entry.AdditionalMetadata, "label").ShouldBe("Period 100", "the usual label is still there beside the reason");
    }

    [Fact]
    public async Task An_activity_that_changes_no_column_still_gets_its_entry()
    {
        // Open to Open: nothing to save, but the person asked for a reopening and the log says so.
        await InPeriodAsync(async db => (await db.Periods.SingleAsync(p => p.Id == Period, Ct)).Reopen("checking"));

        (await EventsAsync()).ShouldHaveSingleItem().ActivityType.ShouldBe("ReopenPeriod");
    }

    [Fact]
    public async Task A_raised_activity_is_written_once()
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var db = PersistenceFixture.Db(scope);
        (await db.Periods.SingleAsync(p => p.Id == Period, Ct)).Close();

        await db.SaveChangesAsync(Ct);
        await db.SaveChangesAsync(Ct);

        (await EventsAsync()).Count.ShouldBe(1, "saving again raises nothing again");
    }

    [Fact]
    public async Task A_posting_the_period_refuses_leaves_no_event_behind()
    {
        await fixture.AddPeriodAsync(1, 101, FinancialPeriodStatus.Closed, start: new DateOnly(2026, 11, 1), end: new DateOnly(2026, 11, 30));
        await fixture.ClearOutboxAsync();

        await using var scope = fixture.NewScope(org => org.SetScoped(1, 10, 101, BranchAccess.All));
        var db = PersistenceFixture.Db(scope);
        db.Receipts.Add(new Receipt { Date = new DateOnly(2026, 11, 10) });
        await Should.ThrowAsync<CompanyERP.SharedKernel.Results.DomainException>(() => db.SaveChangesAsync(Ct));

        (await EventsAsync()).ShouldBeEmpty("an event describing a change that never happened");
    }
}
