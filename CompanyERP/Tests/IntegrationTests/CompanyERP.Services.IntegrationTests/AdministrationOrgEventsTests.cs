using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Every change of a company or a branch is queued for Identity, in the same transaction as the change, as an <c>OrgChangedEvent</c> in Administration's outbox,
/// and delivered to Identity's internal endpoint by the outbox like every other event. The rows of the outbox are read straight from the database; delivery is
/// to the stand-in for Identity that records what it is sent (see <see cref="OrgEventsDestination"/>), which can be made to refuse or to be down.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class AdministrationOrgEventsTests(PlatformFixture platform)
{
    private const string Companies = "/api/v1/administration/companies";
    private const string Branches = "/api/v1/administration/branches";

    private static readonly string[] EventFields =
        ["eventId", "occurredAt", "entity", "change", "id", "companyId", "code", "name", "isActive", "isDeleted", "changedBy"];

    private Task<AdminPerson> ManagerAsync() => AdminPerson.ManagerAsync(platform);

    private static string CompanyUrl(JsonElement company) => $"{Companies}/{company.Id().ToString(CultureInfo.InvariantCulture)}";

    private static string BranchUrl(JsonElement branch) => $"{Branches}/{branch.Id().ToString(CultureInfo.InvariantCulture)}";

    private static async Task<List<JsonElement>> EventsOfAsync(string entity, long id) => [.. (await AdminDb.OrgEventsOfAsync(entity, id)).Select(row => row.Event)];

    private static string[] Changes(IEnumerable<JsonElement> events) => [.. events.Select(evt => evt.StringProperty("change")!)];

    private static DateTimeOffset At(JsonElement evt) => DateTimeOffset.Parse(evt.StringProperty("occurredAt")!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    /// <summary>The state of one queued event, as the receiver will read it.</summary>
    private static void ShouldSay(JsonElement evt, string change, string name, bool active, bool deleted)
    {
        evt.StringProperty("change").ShouldBe(change);
        evt.StringProperty("name").ShouldBe(name);
        evt.GetProperty("isActive").GetBoolean().ShouldBe(active);
        evt.GetProperty("isDeleted").GetBoolean().ShouldBe(deleted);
    }

    // --- one event for each transition ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Making_a_company_queues_one_event_that_says_what_it_is_who_made_it_and_when()
    {
        var admin = await ManagerAsync();
        var before = TimeProvider.System.GetUtcNow();

        var company = await admin.MakeCompanyAsync(code: AdminNames.Code("Evt"), name: "Evented Company");

        var after = TimeProvider.System.GetUtcNow();
        var rows = await AdminDb.OrgEventsOfAsync("company", company.Id());
        var evt = rows.ShouldHaveSingleItem().Event;

        evt.PropertyNames().ShouldBe(EventFields, ignoreOrder: true);
        evt.StringProperty("change").ShouldBe("Created");
        evt.StringProperty("entity").ShouldBe("company");
        evt.GetProperty("id").GetInt64().ShouldBe(company.Id());
        evt.GetProperty("companyId").GetInt64().ShouldBe(company.Id(), "for a company the company is itself");
        evt.StringProperty("code").ShouldBe(company.Text("code"));
        evt.StringProperty("name").ShouldBe("Evented Company");
        evt.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        evt.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
        evt.GetProperty("changedBy").GetInt64().ShouldBe(admin.UserId, "the person the token names");
        At(evt).ShouldBeInRange(before.AddSeconds(-1), after.AddSeconds(1));
        Guid.Parse(evt.StringProperty("eventId")!).ShouldNotBe(Guid.Empty);
        rows[0].Status.ShouldBe("0", "waiting to be delivered");

        var row = (await AdminDb.RowsAsync(
            "SELECT destination, type, attempts, created_by FROM administration.outbox_messages WHERE event_id = @event",
            ("event", Guid.Parse(evt.StringProperty("eventId")!))))[0];
        row[0].ShouldBe("identity");
        row[1].ShouldBe("org.changed");
        row[2].ShouldBe("0");
        row[3].ShouldBe(admin.UserId.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Each_transition_of_a_company_is_one_event_with_the_state_it_has_after_it()
    {
        var admin = await ManagerAsync();
        var company = await admin.MakeCompanyAsync(name: "Original");
        var path = CompanyUrl(company);
        var code = company.Text("code");

        // A new name.
        using var renamed = await admin.PutAsync(path, new { code, name = "Renamed", isActive = true, version = company.Version() });
        var afterRename = await renamed.ReadJsonAsync();

        // A change nobody else keeps a copy of is still a change of the company, and is announced.
        using var phoned = await admin.PutAsync(path, new { code, name = "Renamed", phone = "123", isActive = true, version = afterRename.Version() });
        var afterPhone = await phoned.ReadJsonAsync();

        // Switched off, and again (which changes nothing), then on.
        (await admin.PostAsync($"{path}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{path}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{path}/activate")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Saving exactly what is stored changes nothing.
        using var current = await admin.GetAsync(path);
        var now = await current.ReadJsonAsync();
        (await admin.PutAsync(path, new { code, name = "Renamed", phone = "123", isActive = true, version = now.Version() })).StatusCode.ShouldBe(HttpStatusCode.OK);
        _ = afterPhone;

        // Deleted (twice), restored (twice).
        (await admin.DeleteAsync(path)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.DeleteAsync(path)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.PostAsync($"{path}/restore")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{path}/restore")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var events = await EventsOfAsync("company", company.Id());

        Changes(events).ShouldBe(["Created", "Updated", "Updated", "Updated", "Updated", "Deleted", "Restored"]);
        ShouldSay(events[0], "Created", "Original", active: true, deleted: false);
        ShouldSay(events[1], "Updated", "Renamed", active: true, deleted: false);
        ShouldSay(events[2], "Updated", "Renamed", active: true, deleted: false);
        ShouldSay(events[3], "Updated", "Renamed", active: false, deleted: false);
        ShouldSay(events[4], "Updated", "Renamed", active: true, deleted: false);
        ShouldSay(events[5], "Deleted", "Renamed", active: true, deleted: true);
        ShouldSay(events[6], "Restored", "Renamed", active: true, deleted: false);

        events.Select(evt => evt.StringProperty("eventId")).Distinct().Count().ShouldBe(events.Count, "every change has an id of its own");
        events.Select(At).ShouldBe(events.Select(At).Order(), "they happened in this order");
        events.Select(At).Distinct().Count().ShouldBe(events.Count, "and no two share a moment, which is what makes the newest win at the receiver");
    }

    [Fact]
    public async Task Each_transition_of_a_branch_is_one_event_that_names_its_company()
    {
        var admin = await ManagerAsync();
        var company = await admin.MakeCompanyAsync();
        admin.UseCompany(company.Id());
        var branch = await admin.MakeBranchAsync(company.Id(), name: "Original Branch");
        var path = BranchUrl(branch);
        var code = branch.Text("code");

        using var renamed = await admin.PutAsync(path, new { code, name = "Renamed Branch", isActive = true, version = branch.Version() }, company.Id());
        var afterRename = await renamed.ReadJsonAsync();
        (await admin.PutAsync(path, new { code, name = "Renamed Branch", isActive = true, version = afterRename.Version() }, company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{path}/deactivate", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{path}/deactivate", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"{path}/activate", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.DeleteAsync(path, company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.DeleteAsync(path, company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.PostAsync($"{path}/restore", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);

        var events = await EventsOfAsync("branch", branch.Id());

        Changes(events).ShouldBe(["Created", "Updated", "Updated", "Updated", "Deleted", "Restored"], "the save that changed nothing, and the repeated switch and delete, made none");
        ShouldSay(events[0], "Created", "Original Branch", active: true, deleted: false);
        ShouldSay(events[1], "Updated", "Renamed Branch", active: true, deleted: false);
        ShouldSay(events[2], "Updated", "Renamed Branch", active: false, deleted: false);
        ShouldSay(events[3], "Updated", "Renamed Branch", active: true, deleted: false);
        ShouldSay(events[4], "Deleted", "Renamed Branch", active: true, deleted: true);
        ShouldSay(events[5], "Restored", "Renamed Branch", active: true, deleted: false);

        foreach (var evt in events)
        {
            evt.PropertyNames().ShouldBe(EventFields, ignoreOrder: true);
            evt.StringProperty("entity").ShouldBe("branch");
            evt.GetProperty("id").GetInt64().ShouldBe(branch.Id());
            evt.GetProperty("companyId").GetInt64().ShouldBe(company.Id(), "the company the branch belongs to, even in the event of its creation, before the platform has stamped it");
            evt.StringProperty("code").ShouldBe(code);
            evt.GetProperty("changedBy").GetInt64().ShouldBe(admin.UserId);
        }

        events.Select(At).Distinct().Count().ShouldBe(events.Count);
    }

    [Fact]
    public async Task A_company_that_is_made_switched_off_says_so_in_its_first_event()
    {
        var admin = await ManagerAsync();

        var company = await admin.MakeCompanyAsync(active: false);

        var evt = (await EventsOfAsync("company", company.Id())).ShouldHaveSingleItem();
        evt.StringProperty("change").ShouldBe("Created");
        evt.GetProperty("isActive").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task What_is_changed_by_a_form_that_also_switches_is_one_event_not_two()
    {
        var admin = await ManagerAsync();
        var company = await admin.MakeCompanyAsync(name: "Before");

        (await admin.PutAsync(CompanyUrl(company), new { code = company.Text("code"), name = "After", isActive = false, version = company.Version() })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var events = await EventsOfAsync("company", company.Id());
        Changes(events).ShouldBe(["Created", "Updated"]);
        ShouldSay(events[1], "Updated", "After", active: false, deleted: false);
    }

    [Fact]
    public async Task A_request_that_is_refused_queues_nothing()
    {
        var admin = await ManagerAsync();
        var company = await admin.MakeCompanyAsync();
        admin.UseCompany(company.Id());
        var branch = await admin.MakeBranchAsync(company.Id());
        var other = await admin.MakeCompanyAsync();
        var path = CompanyUrl(company);

        // A clash of codes, a form with a mistake, a stale version, an id that is not there, a company that still has branches.
        (await admin.PostAsync(Companies, new { code = company.Text("code"), name = "Clash" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await admin.PostAsync(Companies, new { code = "", name = "" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await admin.PutAsync(path, new { code = company.Text("code"), name = "Stale", isActive = true, version = company.Version() + 1000 })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await admin.PutAsync(path, new { code = other.Text("code"), name = "Takes a code", isActive = true, version = company.Version() })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await admin.DeleteAsync(path)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await admin.PostAsync($"{Companies}/999999999/deactivate")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.PostAsync(Branches, new { code = branch.Text("code"), name = "Clash" }, company.Id())).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        Changes(await EventsOfAsync("company", company.Id())).ShouldBe(["Created"]);
        Changes(await EventsOfAsync("branch", branch.Id())).ShouldBe(["Created"]);
        Changes(await EventsOfAsync("company", other.Id())).ShouldBe(["Created"]);
    }

    // --- delivery --------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_events_are_delivered_to_the_internal_endpoint_of_identity_with_its_key_in_the_order_they_happened()
    {
        var admin = await ManagerAsync();
        var company = await admin.MakeCompanyAsync(name: "Delivered");
        admin.UseCompany(company.Id());
        var branch = await admin.MakeBranchAsync(company.Id(), name: "Delivered Branch");
        (await admin.PostAsync($"{CompanyUrl(company)}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);

        await platform.FlushOutboxesAsync();

        var deliveries = platform.OrgEvents.Deliveries.Where(delivery => delivery.Events.Any(evt => evt.GetProperty("id").GetInt64() == company.Id() || evt.GetProperty("id").GetInt64() == branch.Id())).ToList();
        deliveries.ShouldNotBeEmpty();
        deliveries.ShouldAllBe(delivery => delivery.Path == "/internal/v1/org-events", "the address Identity listens on");
        deliveries.ShouldAllBe(delivery => delivery.ApiKey == ServiceFactory<IdentityApi>.InternalKey, "the key Identity accepts on its internal port");

        var received = platform.OrgEvents.Events.Where(evt => evt.GetProperty("id").GetInt64() == company.Id()).ToList();
        Changes(received).ShouldBe(["Created", "Updated"]);
        Changes(platform.OrgEvents.Events.Where(evt => evt.GetProperty("id").GetInt64() == branch.Id())).ShouldBe(["Created"]);
        received.ShouldAllBe(evt => evt.PropertyNames().Length == EventFields.Length);

        (await AdminDb.OrgEventsOfAsync("company", company.Id())).ShouldAllBe(row => row.Status == "1", "delivered");
        (await AdminDb.OrgEventsOfAsync("branch", branch.Id())).ShouldAllBe(row => row.Status == "1");
    }

    [Fact]
    public async Task What_identity_is_told_and_what_the_activity_log_is_told_are_separate_deliveries_and_one_being_down_does_not_hold_back_the_other()
    {
        var admin = await ManagerAsync();
        var company = await admin.MakeCompanyAsync(name: "Independent");
        await platform.FlushOutboxesAsync();

        try
        {
            platform.AuditOutage.Down = true;
            var second = await admin.MakeCompanyAsync(name: "While the log is down");
            await platform.FlushOutboxesAsync();

            // Identity was told; the activity log has not been, and keeps the entry waiting.
            Changes(platform.OrgEvents.Events.Where(evt => evt.GetProperty("id").GetInt64() == second.Id())).ShouldBe(["Created"]);
            (await AdminLog.OfRecordAsync("Company", second.Id())).ShouldBeEmpty();
        }
        finally
        {
            platform.AuditOutage.Down = false;
        }

        await platform.FlushOutboxesAsync();
        (await AdminLog.OfRecordAsync("Company", company.Id())).Select(entry => entry.Type).ShouldBe(["Create"]);
    }

    [Fact]
    public async Task While_identity_is_down_the_events_wait_uncounted_and_are_delivered_when_it_is_back()
    {
        var admin = await ManagerAsync();
        await platform.FlushOutboxesAsync();

        try
        {
            platform.OrgEvents.Answer = OrgEventsAnswer.Down;
            var company = await admin.MakeCompanyAsync(name: "Waits for Identity");
            await platform.FlushOutboxesAsync();

            var waiting = (await AdminDb.RowsAsync("SELECT status, attempts FROM administration.outbox_messages WHERE destination = 'identity' AND payload ->> 'id' = @id", ("id", company.Id().ToString(CultureInfo.InvariantCulture))));
            waiting.ShouldHaveSingleItem().ShouldBe(["0", "0"], "pending, and the outage was not counted against the event");
            platform.OrgEvents.Attempts.SelectMany(attempt => attempt.Events).Count(evt => evt.GetProperty("id").GetInt64() == company.Id()).ShouldBe(1, "it was tried");
            platform.OrgEvents.Events.Count(evt => evt.GetProperty("id").GetInt64() == company.Id()).ShouldBe(0, "and Identity has not been told");

            platform.OrgEvents.Answer = OrgEventsAnswer.Accept;
            await MakeEverythingDueAsync();
            await platform.FlushOutboxesAsync();

            (await AdminDb.OrgEventsOfAsync("company", company.Id())).ShouldHaveSingleItem().Status.ShouldBe("1");
            Changes(platform.OrgEvents.Events.Where(evt => evt.GetProperty("id").GetInt64() == company.Id())).ShouldBe(["Created"]);
        }
        finally
        {
            platform.OrgEvents.Answer = OrgEventsAnswer.Accept;
        }
    }

    [Fact]
    public async Task An_event_identity_refuses_is_counted_as_a_rejection_and_is_still_delivered_once_it_is_accepted()
    {
        var admin = await ManagerAsync();
        await platform.FlushOutboxesAsync();
        JsonElement company;

        try
        {
            platform.OrgEvents.Answer = OrgEventsAnswer.RejectEach;
            company = await admin.MakeCompanyAsync(name: "Refused once");
            await platform.FlushOutboxesAsync();

            var row = (await AdminDb.RowsAsync(
                "SELECT status, attempts, last_error FROM administration.outbox_messages WHERE destination = 'identity' AND payload ->> 'id' = @id",
                ("id", company.Id().ToString(CultureInfo.InvariantCulture)))).ShouldHaveSingleItem();
            row[0].ShouldBe("0", "still waiting: one rejection is not the end");
            row[1].ShouldBe("1");
            row[2].ShouldContain("refused by the test");
        }
        finally
        {
            platform.OrgEvents.Answer = OrgEventsAnswer.Accept;
        }

        await MakeEverythingDueAsync();
        await platform.FlushOutboxesAsync();

        (await AdminDb.OrgEventsOfAsync("company", company.Id())).ShouldHaveSingleItem().Status.ShouldBe("1");
    }

    [Fact]
    public async Task An_answer_that_identity_cannot_give_yet_is_an_outage_and_not_a_rejection()
    {
        var admin = await ManagerAsync();
        await platform.FlushOutboxesAsync();

        try
        {
            // 503: the copy of a company it needs does not exist yet, so it asks to be tried again later without holding anything against the event.
            platform.OrgEvents.Answer = OrgEventsAnswer.NotYet;
            var company = await admin.MakeCompanyAsync(name: "Not yet");
            await platform.FlushOutboxesAsync();

            var row = (await AdminDb.RowsAsync("SELECT status, attempts FROM administration.outbox_messages WHERE destination = 'identity' AND payload ->> 'id' = @id", ("id", company.Id().ToString(CultureInfo.InvariantCulture)))).ShouldHaveSingleItem();
            row.ShouldBe(["0", "0"]);
        }
        finally
        {
            platform.OrgEvents.Answer = OrgEventsAnswer.Accept;
        }

        await MakeEverythingDueAsync();
        await platform.FlushOutboxesAsync();
    }

    /// <summary>An outage or a rejection puts a wait on an event; the tests do not wait it out.</summary>
    private static Task MakeEverythingDueAsync() =>
        AdminDb.ExecuteAsync("UPDATE administration.outbox_messages SET next_attempt_at = now() - interval '1 second' WHERE status = 0 AND destination = 'identity'");
}
