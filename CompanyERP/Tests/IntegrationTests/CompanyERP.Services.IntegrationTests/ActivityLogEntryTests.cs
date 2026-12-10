using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>One entry in full, the history of one record, what one person did, and what the screen offers to filter by.</summary>
[Collection(SharedPlatform.Name)]
public sealed class ActivityLogEntryTests(PlatformFixture platform)
{
    private static readonly DateTimeOffset T0 = new(2026, 4, 1, 9, 0, 0, TimeSpan.Zero);

    private async Task<string> ViewerAsync() =>
        (await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View)).UseEveryCompany().Token;

    // ---- One entry -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task One_entry_is_given_in_full_with_its_values_as_objects()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();
        var entry = new ProbeEntry
        {
            EntityName = entity,
            RecordId = "41",
            OccurredAt = T0,
            UserId = 4242,
            Username = "ada",
            CompanyId = 7,
            BranchId = 70,
            FinancialPeriodId = 700,
            ActivityType = ActivityTypes.ChangeUserRole,
            ModuleName = "Administration",
            SectionName = "Basic",
            ActionDescription = "Changed the roles of 'linus' (added Accountant)",
            OldValues = new { roles = new[] { new { id = 1, name = "Viewer" } } },
            NewValues = new { roles = new[] { new { id = 1, name = "Viewer" }, new { id = 3, name = "Accountant" } } },
            AdditionalMetadata = new { label = "linus", labels = new { record = "Linus Other", company = "Acme", values = new { roleId = new Dictionary<string, string> { ["3"] = "Accountant" } } } },
            IpAddress = "203.0.113.9",
            BrowserInformation = "Mozilla/5.0 (test)",
            DeviceInformation = "Desktop",
            RequestId = "0HN-request",
            CorrelationId = "corr-123",
        };
        await AuditProbe.IngestAsync(platform, entry);
        var id = (await AuditProbe.IdsOfEventsAsync([entry.EventId]))[entry.EventId];

        var detail = await AuditProbe.ReadAsync(platform, AuditProbe.DetailOf(id), token);

        detail.PropertyNames().ShouldBe(
        [
            "id", "activityDateTime", "userId", "username", "companyId", "companyName", "branchId", "branchName", "financialPeriodId", "financialPeriodName",
            "activityType", "module", "section", "entity", "recordId", "actionDescription", "sourceService",
            "eventId", "oldValues", "newValues", "additionalMetadata", "ipAddress", "browser", "device", "requestId", "correlationId",
        ], ignoreOrder: true);
        detail.GetProperty("id").GetInt64().ShouldBe(id);
        detail.GetProperty("eventId").GetGuid().ShouldBe(entry.EventId);
        detail.StringProperty("activityType").ShouldBe("ChangeUserRole");
        detail.StringProperty("companyName").ShouldBe("Acme");
        detail.StringProperty("ipAddress").ShouldBe("203.0.113.9");
        detail.StringProperty("browser").ShouldBe("Mozilla/5.0 (test)");
        detail.StringProperty("device").ShouldBe("Desktop");
        detail.StringProperty("requestId").ShouldBe("0HN-request");
        detail.StringProperty("correlationId").ShouldBe("corr-123");

        // The values are JSON, not text that holds JSON.
        detail.GetProperty("oldValues").ValueKind.ShouldBe(JsonValueKind.Object);
        detail.GetProperty("oldValues").GetProperty("roles").GetArrayLength().ShouldBe(1);
        detail.GetProperty("newValues").GetProperty("roles")[1].StringProperty("name").ShouldBe("Accountant");
        detail.GetProperty("additionalMetadata").ValueKind.ShouldBe(JsonValueKind.Object);
        detail.GetProperty("additionalMetadata").GetProperty("labels").GetProperty("values").GetProperty("roleId").StringProperty("3").ShouldBe("Accountant");
    }

    [Fact]
    public async Task An_entry_with_no_values_says_null_not_empty_text()
    {
        var token = await ViewerAsync();
        var entry = new ProbeEntry { EntityName = AuditProbe.NewEntity(), ActivityType = ActivityTypes.Login, ModuleName = "Authentication", SectionName = null };
        await AuditProbe.IngestAsync(platform, entry);
        var id = (await AuditProbe.IdsOfEventsAsync([entry.EventId]))[entry.EventId];

        var detail = await AuditProbe.ReadAsync(platform, AuditProbe.DetailOf(id), token);

        foreach (var name in new[] { "oldValues", "newValues", "additionalMetadata", "ipAddress", "browser", "device", "requestId", "correlationId", "section", "userId" })
        {
            detail.GetProperty(name).ValueKind.ShouldBe(JsonValueKind.Null, name);
        }
    }

    [Fact]
    public async Task An_entry_that_does_not_exist_is_a_404_with_the_stable_code()
    {
        var token = await ViewerAsync();

        using var response = await AuditProbe.GetAsync(platform, AuditProbe.DetailOf(long.MaxValue), token);

        await response.ProblemAsync(HttpStatusCode.NotFound, "activity.not_found");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("-1")]
    public async Task An_id_that_is_not_a_number_is_no_route_at_all(string id)
    {
        var token = await ViewerAsync();

        using var response = await AuditProbe.GetAsync(platform, $"{AuditProbe.BasePath}/{id}", token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---- The history of a record -------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_history_of_a_record_is_oldest_first_with_the_properties_each_entry_changed()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity("Histo");
        await AuditProbe.IngestAsync(platform,
            new ProbeEntry { EntityName = entity, RecordId = "9", OccurredAt = T0.AddMinutes(2), ActivityType = ActivityTypes.Update, ActionDescription = "second", OldValues = new { displayName = "Ada" }, NewValues = new { displayName = "Ada L." } },
            new ProbeEntry { EntityName = entity, RecordId = "9", OccurredAt = T0, ActivityType = ActivityTypes.Create, ActionDescription = "first", NewValues = new { username = "ada", displayName = "Ada", isActive = true } },
            new ProbeEntry { EntityName = entity, RecordId = "9", OccurredAt = T0.AddMinutes(3), ActivityType = ActivityTypes.Delete, ActionDescription = "third", OldValues = new { username = "ada", displayName = "Ada L." } },
            new ProbeEntry { EntityName = entity, RecordId = "9", OccurredAt = T0.AddMinutes(4), ActivityType = ActivityTypes.Login, ActionDescription = "no values at all" },
            new ProbeEntry { EntityName = entity, RecordId = "10", OccurredAt = T0.AddMinutes(1), ActionDescription = "another record" },
            new ProbeEntry { EntityName = entity + "x", RecordId = "9", OccurredAt = T0.AddMinutes(1), ActionDescription = "another entity" });

        var history = await AuditProbe.ReadAsync(platform, AuditProbe.HistoryOf(entity, "9"), token);

        history.ValueKind.ShouldBe(JsonValueKind.Array);
        var entries = history.EnumerateArray().ToList();
        entries.Select(entry => entry.StringProperty("actionDescription")).ShouldBe(["first", "second", "third", "no values at all"]);
        entries.Select(entry => entry.GetProperty("changedProperties").EnumerateArray().Select(name => name.GetString()!).ToArray()).ToArray().ShouldBe(
        [
            ["displayName", "isActive", "username"],
            ["displayName"],
            ["displayName", "username"],
            [],
        ]);
        entries[0].PropertyNames().ShouldBe(
        [
            "changedProperties", "id", "activityDateTime", "userId", "username", "companyId", "companyName", "branchId", "branchName", "financialPeriodId", "financialPeriodName",
            "activityType", "module", "section", "entity", "recordId", "actionDescription", "sourceService",
        ], ignoreOrder: true);
    }

    [Fact]
    public async Task A_record_the_log_knows_nothing_about_is_a_404_not_an_empty_history()
    {
        var token = await ViewerAsync();

        using var response = await AuditProbe.GetAsync(platform, AuditProbe.HistoryOf(AuditProbe.NewEntity(), "1"), token);

        await response.ProblemAsync(HttpStatusCode.NotFound, "activity.not_found");
    }

    [Fact]
    public async Task A_history_is_cut_at_five_hundred_entries_the_oldest_ones()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity("Long");
        await AuditProbe.IngestAsync(platform, [.. Enumerable.Range(0, 501).Select(index => new ProbeEntry { EntityName = entity, RecordId = "1", OccurredAt = T0.AddSeconds(index), ActionDescription = $"n{index}" })]);

        var history = (await AuditProbe.ReadAsync(platform, AuditProbe.HistoryOf(entity, "1"), token)).EnumerateArray().ToList();

        history.Count.ShouldBe(500);
        history[0].StringProperty("actionDescription").ShouldBe("n0");
        history[^1].StringProperty("actionDescription").ShouldBe("n499");
    }

    [Fact]
    public async Task A_record_id_and_an_entity_with_odd_characters_are_found_by_their_address()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity("Odd");
        const string recordId = "a b/c?d#e&f%20g";
        await AuditProbe.IngestAsync(platform, new ProbeEntry { EntityName = entity, RecordId = recordId, ActionDescription = "found" });

        // A slash cannot travel in a segment of the address, so a record id with one is not reachable this way; every other character is.
        var plain = "a b?d#e&f%20g";
        await AuditProbe.IngestAsync(platform, new ProbeEntry { EntityName = entity, RecordId = plain, ActionDescription = "plain" });

        var history = (await AuditProbe.ReadAsync(platform, AuditProbe.HistoryOf(entity, plain), token)).EnumerateArray().ToList();

        history.Select(entry => entry.StringProperty("actionDescription")).ShouldBe(["plain"]);
    }

    // ---- What a person did ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_a_person_did_is_their_entries_newest_first_a_page_at_a_time()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity("Work");
        var ada = AuditProbe.NewUserId();
        var linus = ada + 1;
        var entries = new[]
        {
            new ProbeEntry { EntityName = entity, UserId = ada, OccurredAt = T0, ActionDescription = "ada 1" },
            new ProbeEntry { EntityName = entity, UserId = linus, OccurredAt = T0.AddMinutes(1), ActionDescription = "linus 1" },
            new ProbeEntry { EntityName = entity, UserId = ada, OccurredAt = T0.AddMinutes(2), ActionDescription = "ada 2" },
            new ProbeEntry { EntityName = entity, UserId = ada, OccurredAt = T0.AddMinutes(2), ActionDescription = "ada 3" },
            new ProbeEntry { EntityName = entity, UserId = null, OccurredAt = T0.AddMinutes(3), ActionDescription = "nobody" },
        };
        await AuditProbe.IngestAsync(platform, entries);
        var ids = await AuditProbe.IdsOfEventsAsync(entries.Select(entry => entry.EventId));

        var first = await AuditProbe.ReadAsync(platform, AuditProbe.OfUser(ada, "limit=2"), token);
        first.PropertyNames().ShouldBe(["items", "olderCursor", "newerCursor"]);
        AuditProbe.IdsOf(first).ShouldBe([ids[entries[3].EventId], ids[entries[2].EventId]], "the two made at the same moment, the later id first");

        var second = await AuditProbe.ReadAsync(platform, AuditProbe.OfUser(ada, $"limit=2&before={AuditProbe.CursorOf(first, "olderCursor")}"), token);
        AuditProbe.IdsOf(second).ShouldBe([ids[entries[0].EventId]]);
        AuditProbe.CursorOf(second, "olderCursor").ShouldBeNull();

        var back = await AuditProbe.ReadAsync(platform, AuditProbe.OfUser(ada, $"limit=2&after={AuditProbe.CursorOf(second, "newerCursor")}"), token);
        AuditProbe.IdsOf(back).ShouldBe(AuditProbe.IdsOf(first));
    }

    [Fact]
    public async Task What_a_person_did_takes_the_same_filters_and_the_person_in_the_address_wins()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity("Work");
        var ada = AuditProbe.NewUserId();
        var linus = ada + 1;
        await AuditProbe.IngestAsync(platform,
            new ProbeEntry { EntityName = entity, UserId = ada, ActivityType = "Create", ActionDescription = "ada create" },
            new ProbeEntry { EntityName = entity, UserId = ada, ActivityType = "Update", ActionDescription = "ada update" },
            new ProbeEntry { EntityName = entity, UserId = linus, ActivityType = "Create", ActionDescription = "linus create" });

        async Task<string[]> DescriptionsOfAsync(string path) =>
            [.. (await AuditProbe.ReadAsync(platform, path, token)).GetProperty("items").EnumerateArray().Select(item => item.StringProperty("actionDescription")!).Order()];

        (await DescriptionsOfAsync(AuditProbe.OfUser(ada, $"entity={entity}&activityType=Create"))).ShouldBe(["ada create"]);
        (await DescriptionsOfAsync(AuditProbe.OfUser(ada, $"entity={entity}&userId={linus}"))).ShouldBe(["ada create", "ada update"]);
        (await DescriptionsOfAsync(AuditProbe.OfUser(ada, $"entity={entity}&search=UPDATE"))).ShouldBe(["ada update"]);
    }

    [Fact]
    public async Task A_person_who_did_nothing_has_an_empty_page_not_an_error()
    {
        var token = await ViewerAsync();

        var page = await AuditProbe.ReadAsync(platform, AuditProbe.OfUser(AuditProbe.NewUserId()), token);

        AuditProbe.IdsOf(page).ShouldBeEmpty();
        AuditProbe.CursorOf(page, "olderCursor").ShouldBeNull();
        AuditProbe.CursorOf(page, "newerCursor").ShouldBeNull();
    }

    // ---- What the screen offers -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_meta_offers_the_activity_types_of_the_platform_and_the_values_the_log_holds()
    {
        var token = await ViewerAsync();
        await AuditProbe.IngestAsync(platform, new ProbeEntry { EntityName = AuditProbe.NewEntity(), ModuleName = "Administration", SectionName = "Basic" });

        var meta = await AuditProbe.ReadAsync(platform, $"{AuditProbe.BasePath}/meta", token);

        meta.PropertyNames().ShouldBe(["activityTypes", "modules", "sections", "entities", "sourceServices"]);
        meta.GetProperty("activityTypes").EnumerateArray().Select(type => type.GetString()).ShouldBe(ActivityTypes.All);
        Strings(meta, "modules").ShouldContain("Administration");
        Strings(meta, "sections").ShouldContain("Basic");
        Strings(meta, "sourceServices").ShouldContain("identity");
        foreach (var list in new[] { "modules", "sections", "entities", "sourceServices" })
        {
            Strings(meta, list).ShouldBe([.. Strings(meta, list).Distinct().Order(StringComparer.OrdinalIgnoreCase)], $"{list} are distinct and in order");
            Strings(meta, list).ShouldAllBe(value => !string.IsNullOrEmpty(value), list);
        }
    }

    private static string[] Strings(JsonElement meta, string name) => [.. meta.GetProperty(name).EnumerateArray().Select(value => value.GetString()!)];

    [Fact]
    public async Task The_meta_is_the_same_for_everybody_who_may_open_the_log_whatever_their_scope()
    {
        var everything = await ViewerAsync();
        var nothing = (await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View)).Token;

        var a = await AuditProbe.ReadAsync(platform, $"{AuditProbe.BasePath}/meta", everything);
        var b = await AuditProbe.ReadAsync(platform, $"{AuditProbe.BasePath}/meta", nothing);

        b.GetRawText().ShouldBe(a.GetRawText(), "the names of modules and entities are not anyone's data, and are kept for a minute for all");
    }
}
