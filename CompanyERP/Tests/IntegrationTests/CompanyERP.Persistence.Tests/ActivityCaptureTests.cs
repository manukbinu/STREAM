using System.Text.Json;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts.Activity;
using CompanyERP.Persistence.Tests.Support;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Persistence.Tests;

/// <summary>
/// Every audited change becomes an activity event in the outbox, written in the same save as the change. These tests read the
/// outbox straight from PostgreSQL.
/// </summary>
[Collection(PersistenceGroup.Name)]
public sealed class ActivityCaptureTests(PersistenceFixture fixture) : IAsyncLifetime
{
    public ValueTask InitializeAsync() => new(fixture.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<List<ActivityEvent>> EventsAsync()
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));
        var rows = await PersistenceFixture.Db(scope).Set<OutboxMessage>().AsNoTracking().OrderBy(m => m.Id).ToListAsync(Ct);
        return [.. rows.Select(row => JsonSerializer.Deserialize<ActivityEvent>(row.Payload, ActivityJson.Options)!)];
    }

    private async Task<Note> CreateNoteAsync(string title = "first", string? secret = "s3cret")
    {
        await using var scope = fixture.NewScope();
        var db = PersistenceFixture.Db(scope);
        var note = new Note { Title = title, Body = "body", Secret = secret };
        db.Notes.Add(note);
        await db.SaveChangesAsync(Ct);
        return note;
    }

    private static string Text(JsonElement? values, string property) => values!.Value.GetProperty(property).GetString()!;

    [Fact]
    public async Task Creating_a_record_queues_one_create_event_with_who_where_and_what()
    {
        fixture.User.SignIn(42, "ada");
        fixture.Request.IpAddress = "203.0.113.9";
        fixture.Request.UserAgent = "Mozilla/5.0 Test";
        fixture.Request.RequestId = "req-1";
        fixture.Request.CorrelationId = "corr-1";

        var note = await CreateNoteAsync();

        var created = (await EventsAsync()).ShouldHaveSingleItem();
        created.ActivityType.ShouldBe(ActivityTypes.Create);
        created.SourceService.ShouldBe("tests");
        created.UserId.ShouldBe(42);
        created.Username.ShouldBe("ada");
        created.ModuleName.ShouldBe("Testing");
        created.SectionName.ShouldBe("Basic");
        created.EntityName.ShouldBe("Note");
        created.RecordId.ShouldBe(note.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        created.ActionDescription.ShouldBe("Created Note 'first'");
        created.OccurredAt.ShouldBe(PersistenceFixture.Start);
        created.IpAddress.ShouldBe("203.0.113.9");
        created.BrowserInformation.ShouldBe("Mozilla/5.0 Test");
        created.RequestId.ShouldBe("req-1");
        created.CorrelationId.ShouldBe("corr-1");
        created.OldValues.ShouldBeNull();
        Text(created.NewValues, "title").ShouldBe("first");
        Text(created.NewValues, "body").ShouldBe("body");
        Text(created.AdditionalMetadata, "label").ShouldBe("first");
    }

    [Fact]
    public async Task Sensitive_properties_audit_columns_and_the_row_version_never_reach_the_event()
    {
        await CreateNoteAsync(secret: "hunter2-do-not-log");

        var created = (await EventsAsync()).ShouldHaveSingleItem();
        var values = created.NewValues!.Value;

        values.TryGetProperty("secret", out _).ShouldBeFalse();
        foreach (var excluded in new[] { "id", "createdBy", "createdAt", "modifiedBy", "modifiedAt", "deletedBy", "deletedAt", "isDeleted", "xmin" })
        {
            values.TryGetProperty(excluded, out _).ShouldBeFalse($"'{excluded}' is bookkeeping, not business data");
        }

        JsonSerializer.Serialize(created, ActivityJson.Options).ShouldNotContain("hunter2");
    }

    [Fact]
    public async Task An_update_records_only_the_changed_properties_old_and_new()
    {
        var note = await CreateNoteAsync("before");

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            var tracked = await db.Notes.SingleAsync(n => n.Id == note.Id, Ct);
            tracked.Title = "after";
            await db.SaveChangesAsync(Ct);
        }

        var update = (await EventsAsync()).Last();
        update.ActivityType.ShouldBe(ActivityTypes.Update);
        update.ActionDescription.ShouldBe("Updated Note 'after' (title)");
        Text(update.OldValues, "title").ShouldBe("before");
        Text(update.NewValues, "title").ShouldBe("after");
        update.OldValues!.Value.TryGetProperty("body", out _).ShouldBeFalse("unchanged properties are left out");
    }

    [Fact]
    public async Task A_save_that_changes_nothing_worth_recording_queues_no_event()
    {
        var note = await CreateNoteAsync();
        var before = (await EventsAsync()).Count;

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            var tracked = await db.Notes.SingleAsync(n => n.Id == note.Id, Ct);
            tracked.Title = tracked.Title; // assigns the same value
            await db.SaveChangesAsync(Ct);
        }

        (await EventsAsync()).Count.ShouldBe(before);
    }

    [Fact]
    public async Task Deleting_and_restoring_queue_delete_and_restore_events()
    {
        var note = await CreateNoteAsync();

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            db.Notes.Remove(await db.Notes.SingleAsync(n => n.Id == note.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            (await db.Notes.IncludeDeleted().SingleAsync(n => n.Id == note.Id, Ct)).Restore();
            await db.SaveChangesAsync(Ct);
        }

        var events = await EventsAsync();
        events.Select(e => e.ActivityType).ShouldBe([ActivityTypes.Create, ActivityTypes.Delete, ActivityTypes.Restore]);

        var deleted = events[1];
        Text(deleted.OldValues, "title").ShouldBe("first");
        deleted.NewValues.ShouldBeNull();
        deleted.ActionDescription.ShouldBe("Deleted Note 'first'");

        var restored = events[2];
        Text(restored.NewValues, "title").ShouldBe("first");
        restored.OldValues.ShouldBeNull();
    }

    [Fact]
    public async Task Types_marked_not_audited_queue_no_event()
    {
        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            db.Scratches.Add(new Scratch { Text = "temporary" });
            await db.SaveChangesAsync(Ct);
        }

        (await EventsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_change_and_its_event_commit_together_or_not_at_all()
    {
        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            db.Notes.Add(new Note { Title = "fine" });
            db.Notes.Add(new Note { Title = new string('x', 500) }); // longer than the column allows: the save fails
            await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        }

        await using var reader = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));
        var db2 = PersistenceFixture.Db(reader);
        (await db2.Notes.CountAsync(Ct)).ShouldBe(0, "the failed save left no business row");
        (await db2.Set<OutboxMessage>().CountAsync(Ct)).ShouldBe(0, "and no event describing a change that never happened");
    }

    [Fact]
    public async Task A_company_scoped_record_names_its_own_company_in_the_event()
    {
        await fixture.AddBranchesAsync((7, 70));

        await using (var scope = fixture.NewScope(org => org.SetScoped(7, branchId: 70)))
        {
            var db = PersistenceFixture.Db(scope);
            db.Tickets.Add(new Ticket { Subject = "broken printer" });
            await db.SaveChangesAsync(Ct);
        }

        var created = (await EventsAsync()).Where(e => e.EntityName == nameof(Ticket)).ShouldHaveSingleItem();
        created.CompanyId.ShouldBe(7);
        created.BranchId.ShouldBe(70);
        created.FinancialPeriodId.ShouldBeNull("a branch record belongs to no period");
    }

    [Fact]
    public async Task Events_get_distinct_ids_so_redelivery_can_be_recognised()
    {
        await CreateNoteAsync("a");
        await CreateNoteAsync("b");

        var ids = (await EventsAsync()).Select(e => e.EventId).ToList();

        ids.Distinct().Count().ShouldBe(2);
        ids.ShouldAllBe(id => id != Guid.Empty);
    }

    // ---- Explicit events (login, failed login, permission changes, ...) ---------------------------------------------------

    [Fact]
    public async Task A_staged_event_commits_with_the_business_change_it_describes()
    {
        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            scope.ServiceProvider.GetRequiredService<IActivityRecorder>().Stage(
                new ActivityRecord(ActivityTypes.GrantPermission, "Granted 'users.view' to role 'Clerk'", "Administration", "Basic", "Role", "5"));
            db.Notes.Add(new Note { Title = "with permission change" });
            await db.SaveChangesAsync(Ct);
        }

        var events = await EventsAsync();
        events.Select(e => e.ActivityType).ShouldBe([ActivityTypes.GrantPermission, ActivityTypes.Create], ignoreOrder: true);
        events.Single(e => e.ActivityType == ActivityTypes.GrantPermission).EntityName.ShouldBe("Role");
    }

    [Fact]
    public async Task A_staged_event_is_discarded_when_the_unit_of_work_is_never_saved()
    {
        await using (var scope = fixture.NewScope())
        {
            scope.ServiceProvider.GetRequiredService<IActivityRecorder>().Stage(
                new ActivityRecord(ActivityTypes.ChangeUserRole, "Changed role of user 9"));
            // the business transaction fails or is abandoned: SaveChanges is never called
        }

        (await EventsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_recorded_event_survives_even_when_the_business_unit_of_work_is_thrown_away()
    {
        fixture.Request.IpAddress = "198.51.100.7";

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            db.Notes.Add(new Note { Title = "never saved" });

            await scope.ServiceProvider.GetRequiredService<IActivityRecorder>().RecordAsync(
                new ActivityRecord(
                    ActivityTypes.FailedLogin,
                    "Failed sign-in for 'mallory'",
                    UserId: null,
                    Username: "mallory"),
                Ct);
            // ... and the unit of work is abandoned without saving
        }

        var failed = (await EventsAsync()).ShouldHaveSingleItem();
        failed.ActivityType.ShouldBe(ActivityTypes.FailedLogin);
        failed.IpAddress.ShouldBe("198.51.100.7");

        await using var reader = fixture.NewScope();
        (await PersistenceFixture.Db(reader).Notes.CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task An_explicit_event_may_name_a_different_actor_than_the_signed_in_user()
    {
        fixture.User.SignIn(42, "ada");

        await using var scope = fixture.NewScope();
        await scope.ServiceProvider.GetRequiredService<IActivityRecorder>().RecordAsync(
            new ActivityRecord(ActivityTypes.FailedLogin, "Failed sign-in for 'mallory'", UserId: 9, Username: "mallory"),
            Ct);

        var failed = (await EventsAsync()).ShouldHaveSingleItem();
        failed.UserId.ShouldBe(9);
        failed.Username.ShouldBe("mallory");
    }
}
