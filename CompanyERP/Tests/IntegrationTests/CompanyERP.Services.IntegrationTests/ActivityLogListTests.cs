using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The list of the activity log: newest first, a page at a time by position, with filters that all have to hold. Every test makes its own entries, about an entity or a
/// person nobody else has, and reads only those: the log is shared by every test and only grows.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ActivityLogListTests(PlatformFixture platform)
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    private async Task<string> ViewerAsync() =>
        (await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View)).UseEveryCompany().Token;

    private Task<JsonElement> ReadAsync(string path, string token) => AuditProbe.ReadAsync(platform, path, token);

    private async Task<HttpResponseMessage> GetAsync(string path, string token) => await AuditProbe.GetAsync(platform, path, token);

    // ---- The shape ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_is_newest_first_and_each_item_has_the_documented_shape()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();
        var user = AuditProbe.NewUserId();
        var entries = new[]
        {
            new ProbeEntry { EntityName = entity, RecordId = "1", OccurredAt = T0, UserId = user, Username = "ada", ActionDescription = "first" },
            new ProbeEntry
            {
                EntityName = entity, RecordId = "1", OccurredAt = T0.AddMinutes(2), UserId = user, Username = "ada", CompanyId = 7, BranchId = 70, FinancialPeriodId = 700,
                ActivityType = ActivityTypes.Create, ModuleName = "Administration", SectionName = "Basic", ActionDescription = "third",
                AdditionalMetadata = new { label = "Alpha", labels = new { record = "Alpha", company = "Acme Ltd", branch = "Main", financialPeriod = "December 2026" } },
            },
            new ProbeEntry { EntityName = entity, RecordId = "1", OccurredAt = T0.AddMinutes(1), UserId = user, Username = "ada", ActionDescription = "second" },
        };
        await AuditProbe.IngestAsync(platform, entries);

        var page = await ReadAsync(AuditProbe.ListOf(entity), token);

        page.PropertyNames().ShouldBe(["items", "olderCursor", "newerCursor"]);
        var items = page.GetProperty("items").EnumerateArray().ToList();
        items.Select(item => item.StringProperty("actionDescription")).ShouldBe(["third", "second", "first"]);
        AuditProbe.CursorOf(page, "olderCursor").ShouldBeNull("nothing older is left");
        AuditProbe.CursorOf(page, "newerCursor").ShouldBeNull("this is the newest page");

        var item = items[0];
        item.PropertyNames().ShouldBe(
        [
            "id", "activityDateTime", "userId", "username", "companyId", "companyName", "branchId", "branchName", "financialPeriodId", "financialPeriodName",
            "activityType", "module", "section", "entity", "recordId", "actionDescription", "sourceService",
        ]);
        item.GetProperty("id").GetInt64().ShouldBeGreaterThanOrEqualTo(1000);
        DateTimeOffset.Parse(item.StringProperty("activityDateTime")!, CultureInfo.InvariantCulture).ShouldBe(T0.AddMinutes(2));
        item.GetProperty("userId").GetInt64().ShouldBe(user);
        item.StringProperty("username").ShouldBe("ada");
        item.GetProperty("companyId").GetInt64().ShouldBe(7);
        item.StringProperty("companyName").ShouldBe("Acme Ltd", "the names come from the labels the writer put in the entry");
        item.GetProperty("branchId").GetInt64().ShouldBe(70);
        item.StringProperty("branchName").ShouldBe("Main");
        item.GetProperty("financialPeriodId").GetInt64().ShouldBe(700);
        item.StringProperty("financialPeriodName").ShouldBe("December 2026");
        item.StringProperty("activityType").ShouldBe("Create");
        item.StringProperty("module").ShouldBe("Administration");
        item.StringProperty("section").ShouldBe("Basic");
        item.StringProperty("entity").ShouldBe(entity);
        item.StringProperty("recordId").ShouldBe("1");
        item.StringProperty("sourceService").ShouldBe("identity");

        // An entry that carries no company, branch or period says so with nulls, not with missing names, and has no names to give.
        var bare = items[2];
        new[] { "companyId", "companyName", "branchId", "branchName", "financialPeriodId", "financialPeriodName" }
            .ShouldAllBe(name => bare.GetProperty(name).ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task A_name_is_given_only_for_an_id_the_entry_carries()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();
        await AuditProbe.IngestAsync(platform, new ProbeEntry
        {
            EntityName = entity, RecordId = "1", ActionDescription = "labelled but unscoped",
            AdditionalMetadata = new { labels = new { company = "Acme Ltd", branch = "Main", financialPeriod = "December" } },
        });

        var item = (await ReadAsync(AuditProbe.ListOf(entity), token)).GetProperty("items")[0];

        item.GetProperty("companyName").ValueKind.ShouldBe(JsonValueKind.Null, "a label for a company the entry does not carry is not shown");
        item.GetProperty("branchName").ValueKind.ShouldBe(JsonValueKind.Null);
        item.GetProperty("financialPeriodName").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    // ---- Paging ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pages_follow_each_other_without_gaps_or_repeats_even_for_entries_made_at_the_same_moment_and_back_again()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();

        // Eleven entries at six moments, three of them shared: the ties are what a page boundary can fall in the middle of.
        int[] minutes = [0, 0, 0, 1, 2, 2, 3, 4, 4, 4, 5];
        var entries = minutes.Select((minute, index) => new ProbeEntry { EntityName = entity, RecordId = "1", OccurredAt = T0.AddMinutes(minute), ActionDescription = $"entry {index}" }).ToArray();
        await AuditProbe.IngestAsync(platform, entries);
        var ids = await AuditProbe.IdsOfEventsAsync(entries.Select(entry => entry.EventId));

        var expected = entries
            .OrderByDescending(entry => entry.OccurredAt).ThenByDescending(entry => ids[entry.EventId])
            .Select(entry => ids[entry.EventId])
            .ToArray();

        // Forward: "older" from the first page to the last.
        var forward = new List<long[]>();
        var page = await ReadAsync(AuditProbe.ListOf(entity, "limit=3"), token);
        AuditProbe.CursorOf(page, "newerCursor").ShouldBeNull("the first page has nothing newer");
        forward.Add(AuditProbe.IdsOf(page));
        while (AuditProbe.CursorOf(page, "olderCursor") is { } older)
        {
            page = await ReadAsync(AuditProbe.ListOf(entity, $"limit=3&before={older}"), token);
            forward.Add(AuditProbe.IdsOf(page));
            AuditProbe.CursorOf(page, "newerCursor").ShouldNotBeNull("a page reached from a cursor can always go back");
        }

        forward.Select(ids => ids.Length).ShouldBe([3, 3, 3, 2]);
        forward.SelectMany(ids => ids).ToArray().ShouldBe(expected);

        // Backward: from the last page, "newer" all the way to the first.
        var backward = new List<long[]> { forward[^1] };
        while (AuditProbe.CursorOf(page, "newerCursor") is { } newer)
        {
            page = await ReadAsync(AuditProbe.ListOf(entity, $"limit=3&after={newer}"), token);
            backward.Add(AuditProbe.IdsOf(page));
            AuditProbe.CursorOf(page, "olderCursor").ShouldNotBeNull("a page reached from a cursor can always go on the other way");
        }

        backward.Count.ShouldBe(forward.Count);
        backward.Select(ids => ids.Length).ShouldBe([2, 3, 3, 3]);
        backward.AsEnumerable().Reverse().ShouldBe(forward, "each page read backwards is the page that was read forwards");
        AuditProbe.CursorOf(page, "newerCursor").ShouldBeNull("back at the newest");
    }

    [Fact]
    public async Task A_page_that_ends_exactly_at_the_end_has_no_older_cursor_and_the_next_look_is_empty_not_an_error()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();
        var entries = Enumerable.Range(0, 4).Select(index => new ProbeEntry { EntityName = entity, OccurredAt = T0.AddMinutes(index) }).ToArray();
        await AuditProbe.IngestAsync(platform, entries);

        var first = await ReadAsync(AuditProbe.ListOf(entity, "limit=4"), token);
        AuditProbe.IdsOf(first).Length.ShouldBe(4);
        AuditProbe.CursorOf(first, "olderCursor").ShouldBeNull("exactly four, and four were asked for: there is no more, and the answer says so");

        var short1 = await ReadAsync(AuditProbe.ListOf(entity, "limit=3"), token);
        var older = AuditProbe.CursorOf(short1, "olderCursor").ShouldNotBeNull();
        var rest = await ReadAsync(AuditProbe.ListOf(entity, $"limit=3&before={older}"), token);
        AuditProbe.IdsOf(rest).Length.ShouldBe(1);
        AuditProbe.CursorOf(rest, "olderCursor").ShouldBeNull();

        // Past the oldest there is nothing, and the way back is still there.
        var oldest = AuditProbe.CursorOf(rest, "newerCursor").ShouldNotBeNull();
        var pastTheEnd = await ReadAsync(AuditProbe.ListOf(entity, $"limit=3&before={oldest}"), token);
        AuditProbe.IdsOf(pastTheEnd).ShouldBeEmpty();
        AuditProbe.CursorOf(pastTheEnd, "olderCursor").ShouldBeNull();
        AuditProbe.CursorOf(pastTheEnd, "newerCursor").ShouldBe(oldest, "an empty page leads back to where it was asked from");
        AuditProbe.IdsOf(await ReadAsync(AuditProbe.ListOf(entity, $"limit=3&after={oldest}"), token)).Length.ShouldBe(3);
    }

    [Fact]
    public async Task The_page_size_is_fifty_by_default_and_never_more_than_two_hundred()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();
        await AuditProbe.IngestAsync(platform, [.. Enumerable.Range(0, 205).Select(index => new ProbeEntry { EntityName = entity, OccurredAt = T0.AddSeconds(index) })]);

        AuditProbe.IdsOf(await ReadAsync(AuditProbe.ListOf(entity), token)).Length.ShouldBe(50);
        AuditProbe.IdsOf(await ReadAsync(AuditProbe.ListOf(entity, "limit=0"), token)).Length.ShouldBe(50);
        AuditProbe.IdsOf(await ReadAsync(AuditProbe.ListOf(entity, "limit=-4"), token)).Length.ShouldBe(50);
        AuditProbe.IdsOf(await ReadAsync(AuditProbe.ListOf(entity, "limit=7"), token)).Length.ShouldBe(7);
        AuditProbe.IdsOf(await ReadAsync(AuditProbe.ListOf(entity, "limit=200"), token)).Length.ShouldBe(200);
        AuditProbe.IdsOf(await ReadAsync(AuditProbe.ListOf(entity, "limit=100000"), token)).Length.ShouldBe(200);

        var big = await ReadAsync(AuditProbe.ListOf(entity, "limit=100000"), token);
        var rest = await ReadAsync(AuditProbe.ListOf(entity, $"limit=100000&before={AuditProbe.CursorOf(big, "olderCursor")}"), token);
        AuditProbe.IdsOf(rest).Length.ShouldBe(5);
    }

    [Theory]
    [InlineData("before=not-a-cursor")]
    [InlineData("after=!!!")]
    [InlineData("before=MTIzNA")]
    public async Task A_cursor_that_this_service_did_not_give_out_is_a_400_with_a_stable_code(string query)
    {
        var token = await ViewerAsync();

        using var response = await GetAsync($"{AuditProbe.BasePath}?{query}", token);

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "activity.bad_cursor");
        problem.FieldsOf().Length.ShouldBe(1);
    }

    [Fact]
    public async Task Both_directions_at_once_is_a_bad_cursor()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();
        await AuditProbe.IngestAsync(platform, new ProbeEntry { EntityName = entity }, new ProbeEntry { EntityName = entity, OccurredAt = T0.AddDays(1) });
        var cursor = AuditProbe.CursorOf(await ReadAsync(AuditProbe.ListOf(entity, "limit=1"), token), "olderCursor")!;

        using var response = await GetAsync(AuditProbe.ListOf(entity, $"before={cursor}&after={cursor}"), token);

        await response.ProblemAsync(HttpStatusCode.BadRequest, "activity.bad_cursor");
    }

    [Fact]
    public async Task A_cursor_cannot_reach_what_the_person_may_not_see()
    {
        // The viewer sees company 1's entries only. A cursor of an entry of company 2 (made by somebody who sees both) leads nowhere beyond the viewer's own scope.
        var entity = AuditProbe.NewEntity();
        var company1 = AuditProbe.NewUserId();
        var company2 = company1 + 1;
        var entries = new[]
        {
            new ProbeEntry { EntityName = entity, CompanyId = company1, OccurredAt = T0, ActionDescription = "mine, old" },
            new ProbeEntry { EntityName = entity, CompanyId = company2, OccurredAt = T0.AddMinutes(1), ActionDescription = "not mine" },
            new ProbeEntry { EntityName = entity, CompanyId = company1, OccurredAt = T0.AddMinutes(2), ActionDescription = "mine, new" },
        };
        await AuditProbe.IngestAsync(platform, entries);
        var everything = await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View);
        everything.UseEveryCompany();
        var restricted = await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View);
        restricted.UseCompany(company1);

        var all = await ReadAsync(AuditProbe.ListOf(entity, "limit=1"), everything.Token);
        var cursorOfNewest = AuditProbe.CursorOf(all, "olderCursor")!;
        var viaCursor = await ReadAsync(AuditProbe.ListOf(entity, $"before={cursorOfNewest}"), restricted.Token);

        viaCursor.GetProperty("items").EnumerateArray().Select(item => item.StringProperty("actionDescription")).ShouldBe(["mine, old"]);
    }

    // ---- Filters ---------------------------------------------------------------------------------------------------------

    /// <summary>The entries of one entity that a query string lets through, as the descriptions they were given.</summary>
    private async Task<string[]> DescriptionsAsync(string token, string entity, string query)
    {
        var page = await ReadAsync(AuditProbe.ListOf(entity, query), token);
        return [.. page.GetProperty("items").EnumerateArray().Select(item => item.StringProperty("actionDescription")!).Order(StringComparer.Ordinal)];
    }

    [Fact]
    public async Task Every_filter_narrows_the_list_and_those_given_together_must_all_hold()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();
        var ada = AuditProbe.NewUserId();
        var linus = ada + 1;
        long company = ada + 100, otherCompany = ada + 101, branch = ada + 200, otherBranch = ada + 201, period = ada + 300, otherPeriod = ada + 301;

        await AuditProbe.IngestAsync(platform,
            new ProbeEntry { EntityName = entity, ActionDescription = "a", UserId = ada, CompanyId = company, BranchId = branch, FinancialPeriodId = period, ActivityType = "Create", ModuleName = "Administration", SectionName = "Basic", RecordId = "R1", SourceService = "identity" },
            new ProbeEntry { EntityName = entity, ActionDescription = "b", UserId = ada, CompanyId = company, BranchId = otherBranch, FinancialPeriodId = otherPeriod, ActivityType = "Update", ModuleName = "Administration", SectionName = "Activity", RecordId = "R1", SourceService = "administration" },
            new ProbeEntry { EntityName = entity, ActionDescription = "c", UserId = linus, CompanyId = otherCompany, BranchId = branch, ActivityType = "Delete", ModuleName = "Settings", SectionName = "Appearance", RecordId = "R2", SourceService = "identity" },
            new ProbeEntry { EntityName = entity, ActionDescription = "d", UserId = linus, ActivityType = "Login", ModuleName = "Authentication", SectionName = null, RecordId = "R3", SourceService = "identity" });

        (await DescriptionsAsync(token, entity, string.Empty)).ShouldBe(["a", "b", "c", "d"]);
        (await DescriptionsAsync(token, entity, $"userId={ada}")).ShouldBe(["a", "b"]);
        (await DescriptionsAsync(token, entity, $"userId={linus}")).ShouldBe(["c", "d"]);
        (await DescriptionsAsync(token, entity, $"companyId={company}")).ShouldBe(["a", "b"]);
        (await DescriptionsAsync(token, entity, $"companyId={otherCompany}")).ShouldBe(["c"]);
        (await DescriptionsAsync(token, entity, $"branchId={branch}")).ShouldBe(["a", "c"]);
        (await DescriptionsAsync(token, entity, $"financialPeriodId={period}")).ShouldBe(["a"]);
        (await DescriptionsAsync(token, entity, $"financialPeriodId={otherPeriod}")).ShouldBe(["b"]);
        (await DescriptionsAsync(token, entity, "module=Administration")).ShouldBe(["a", "b"]);
        (await DescriptionsAsync(token, entity, "module=Settings&section=Appearance")).ShouldBe(["c"]);
        (await DescriptionsAsync(token, entity, "module=Administration&section=Activity")).ShouldBe(["b"]);
        (await DescriptionsAsync(token, entity, "section=Basic")).ShouldBe(["a"]);
        (await DescriptionsAsync(token, entity, "activityType=Create")).ShouldBe(["a"]);
        (await DescriptionsAsync(token, entity, "activityType=Create&activityType=Delete")).ShouldBe(["a", "c"]);
        (await DescriptionsAsync(token, entity, "activityType=Update,Login")).ShouldBe(["b", "d"]);
        (await DescriptionsAsync(token, entity, "activityType=Nonexistent")).ShouldBeEmpty();
        (await DescriptionsAsync(token, entity, "recordId=R1")).ShouldBe(["a", "b"]);
        (await DescriptionsAsync(token, entity, "sourceService=administration")).ShouldBe(["b"]);
        (await DescriptionsAsync(token, entity, $"userId={ada}&activityType=Update")).ShouldBe(["b"]);
        (await DescriptionsAsync(token, entity, $"userId={ada}&branchId={branch}&companyId={company}")).ShouldBe(["a"]);
        (await DescriptionsAsync(token, entity, $"userId={linus}&companyId={company}")).ShouldBeEmpty("no entry is both");
    }

    [Fact]
    public async Task Filtering_by_a_financial_period_returns_exactly_its_entries_and_nothing_else()
    {
        var token = await ViewerAsync();
        var period = AuditProbe.NewUserId();
        var otherPeriod = period + 1;
        var entityA = AuditProbe.NewEntity("PeriodA");
        var entityB = AuditProbe.NewEntity("PeriodB");

        var inPeriod = new[]
        {
            new ProbeEntry { EntityName = entityA, FinancialPeriodId = period, ActivityType = "CloseFinancialPeriod", ActionDescription = "closed", OccurredAt = T0 },
            new ProbeEntry { EntityName = entityB, FinancialPeriodId = period, ActivityType = "Create", ActionDescription = "a record of the period", OccurredAt = T0.AddMinutes(1) },
            new ProbeEntry { EntityName = entityA, FinancialPeriodId = period, ActivityType = "ReopenFinancialPeriod", ActionDescription = "reopened", OccurredAt = T0.AddMinutes(2) },
        };
        var others = new[]
        {
            new ProbeEntry { EntityName = entityA, FinancialPeriodId = otherPeriod, ActionDescription = "another period", OccurredAt = T0.AddMinutes(3) },
            new ProbeEntry { EntityName = entityA, ActionDescription = "no period at all", OccurredAt = T0.AddMinutes(4) },
        };
        await AuditProbe.IngestAsync(platform, [.. inPeriod, .. others]);
        var ids = await AuditProbe.IdsOfEventsAsync(inPeriod.Select(entry => entry.EventId));

        var page = await ReadAsync($"{AuditProbe.BasePath}?financialPeriodId={period}", token);

        AuditProbe.IdsOf(page).ShouldBe(inPeriod.Reverse().Select(entry => ids[entry.EventId]), "exactly the entries of the period, newest first");
        page.GetProperty("items").EnumerateArray().ShouldAllBe(item => item.GetProperty("financialPeriodId").GetInt64() == period);
    }

    [Fact]
    public async Task The_dates_are_whole_days_of_utc_and_a_full_time_is_that_instant_both_ends_included()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();
        var moments = new (string Name, DateTimeOffset At)[]
        {
            ("before", new(2026, 2, 28, 23, 59, 59, TimeSpan.Zero)),
            ("first of the day", new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)),
            ("last of the day", new(2026, 3, 1, 23, 59, 59, 999, TimeSpan.Zero)),
            ("next day", new(2026, 3, 2, 0, 0, 0, TimeSpan.Zero)),
            ("a week on", new(2026, 3, 8, 12, 0, 0, TimeSpan.Zero)),
        };
        await AuditProbe.IngestAsync(platform, [.. moments.Select(moment => new ProbeEntry { EntityName = entity, OccurredAt = moment.At, ActionDescription = moment.Name })]);

        (await DescriptionsAsync(token, entity, "from=2026-03-01&to=2026-03-01")).ShouldBe(["first of the day", "last of the day"]);
        (await DescriptionsAsync(token, entity, "from=2026-03-01")).ShouldBe(["a week on", "first of the day", "last of the day", "next day"]);
        (await DescriptionsAsync(token, entity, "to=2026-03-01")).ShouldBe(["before", "first of the day", "last of the day"]);
        (await DescriptionsAsync(token, entity, "from=2026-03-02&to=2026-03-08")).ShouldBe(["a week on", "next day"]);
        (await DescriptionsAsync(token, entity, "from=2026-03-01T00:00:00Z&to=2026-03-02T00:00:00Z")).ShouldBe(["first of the day", "last of the day", "next day"]);
        (await DescriptionsAsync(token, entity, "from=2026-03-01T01:00:00%2B01:00&to=2026-03-01T23:59:59.999Z")).ShouldBe(["first of the day", "last of the day"]);
        (await DescriptionsAsync(token, entity, "from=2026-03-01T00:00:00.001Z&to=2026-03-01T23:59:59.998Z")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("from=yesterday", "from")]
    [InlineData("to=2026-13-40", "to")]
    [InlineData("from=2026-03-05&to=2026-03-04", "to")]
    public async Task A_date_that_makes_no_sense_is_a_400_on_its_field(string query, string field)
    {
        var token = await ViewerAsync();

        using var response = await GetAsync($"{AuditProbe.BasePath}?{query}", token);

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldsOf().ShouldBe([field]);
    }

    [Fact]
    public async Task A_number_that_is_not_one_is_refused_by_the_platforms_own_400()
    {
        var token = await ViewerAsync();

        using var response = await GetAsync($"{AuditProbe.BasePath}?userId=ada&limit=lots", token);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }

    // ---- Search ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_search_finds_text_in_any_case_in_the_description_the_persons_name_the_entity_and_the_record_id()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity("Widget");
        var tag = $"zq{Guid.NewGuid():N}"[..12];

        await AuditProbe.IngestAsync(platform,
            new ProbeEntry { EntityName = entity, RecordId = "r1", Username = "someone", ActionDescription = $"Deactivated the user 'LinusOther {tag}'" },
            new ProbeEntry { EntityName = entity, RecordId = "r2", Username = $"Ada{tag}", ActionDescription = "by name" },
            new ProbeEntry { EntityName = entity, RecordId = $"REC-{tag}", Username = "someone", ActionDescription = "by record" },
            new ProbeEntry { EntityName = entity, RecordId = "r4", Username = "someone", ActionDescription = "nothing of it" });

        (await DescriptionsAsync(token, entity, $"search={tag.ToUpperInvariant()}")).ShouldBe([$"Deactivated the user 'LinusOther {tag}'", "by name", "by record"], "the tag is in the description, the name and the record id, whatever the case");
        (await DescriptionsAsync(token, entity, $"search=linusother%20{tag}")).ShouldBe([$"Deactivated the user 'LinusOther {tag}'"]);
        (await DescriptionsAsync(token, entity, $"search=ADA{tag}")).ShouldBe(["by name"]);
        (await DescriptionsAsync(token, entity, $"search=rec-{tag}")).ShouldBe(["by record"]);
        (await DescriptionsAsync(token, entity, "search=")).Length.ShouldBe(4, "an empty search is no search");
        (await DescriptionsAsync(token, entity, "search=no-such-text")).ShouldBeEmpty();

        // The entity is searched too: without narrowing by it, the one text finds what is about it.
        var byEntity = await ReadAsync($"{AuditProbe.BasePath}?search={entity.ToLowerInvariant()}", token);
        AuditProbe.IdsOf(byEntity).Length.ShouldBe(4);
    }

    [Fact]
    public async Task What_is_typed_in_a_search_is_only_text_never_a_pattern()
    {
        var token = await ViewerAsync();
        var entity = AuditProbe.NewEntity();
        var tag = $"{Guid.NewGuid():N}"[..8];

        await AuditProbe.IngestAsync(platform,
            new ProbeEntry { EntityName = entity, ActionDescription = $"100% sure_{tag}" },
            new ProbeEntry { EntityName = entity, ActionDescription = $"100 percent surex{tag}" },
            new ProbeEntry { EntityName = entity, ActionDescription = $"back\\slash{tag}" });

        (await DescriptionsAsync(token, entity, $"search={Uri.EscapeDataString("100% sure_")}")).ShouldBe([$"100% sure_{tag}"], "% and _ are letters here, not wildcards");
        (await DescriptionsAsync(token, entity, $"search={Uri.EscapeDataString("%")}")).ShouldBe([$"100% sure_{tag}"]);
        (await DescriptionsAsync(token, entity, $"search={Uri.EscapeDataString("sure_")}")).ShouldBe([$"100% sure_{tag}"]);
        (await DescriptionsAsync(token, entity, $"search={Uri.EscapeDataString("back\\slash")}")).ShouldBe([$"back\\slash{tag}"]);
        (await DescriptionsAsync(token, entity, $"search={Uri.EscapeDataString("'; DROP TABLE activity.activity_logs; --")}")).ShouldBeEmpty();
    }
}
