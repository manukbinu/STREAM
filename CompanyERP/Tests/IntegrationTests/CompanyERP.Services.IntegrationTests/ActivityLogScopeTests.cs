using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Who sees which entries: the list, one entry, the history of a record and what a person did all answer by the same rule, from the same two companies and their branches, to
/// people who have all of it, part of it, or none of it. What a person may not see is left out of a list and is a 404 when asked for by itself, never a 403.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ActivityLogScopeTests(PlatformFixture platform)
{
    private const string View = PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View;

    private static readonly DateTimeOffset T0 = new(2026, 5, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Two companies with branches, and one entry of each kind about one record of one entity, made by one person.</summary>
    private sealed class World
    {
        public string Entity { get; } = AuditProbe.NewEntity("Scope");

        public long User { get; } = AuditProbe.NewUserId();

        public long A { get; }

        public long A1 { get; }

        public long A2 { get; }

        public long B { get; }

        public long B1 { get; }

        public Dictionary<string, ProbeEntry> Entries { get; } = [];

        public Dictionary<string, long> Ids { get; private set; } = [];

        public World()
        {
            A = User + 10;
            A1 = User + 11;
            A2 = User + 12;
            B = User + 20;
            B1 = User + 21;
        }

        public async Task SeedAsync(PlatformFixture platform)
        {
            var minute = 0;
            ProbeEntry Make(string key, long? company, long? branch)
            {
                var entry = new ProbeEntry
                {
                    EntityName = Entity, RecordId = "R1", UserId = User, CompanyId = company, BranchId = branch, OccurredAt = T0.AddMinutes(minute++), ActionDescription = key,
                    AdditionalMetadata = new { labels = new { company = company is null ? null : $"Company {company}" } },
                };
                Entries[key] = entry;
                return entry;
            }

            await AuditProbe.IngestAsync(platform,
                Make("none", null, null),
                Make("a", A, null),
                Make("a1", A, A1),
                Make("a2", A, A2),
                Make("b", B, null),
                Make("b1", B, B1));

            Ids = (await AuditProbe.IdsOfEventsAsync(Entries.Values.Select(entry => entry.EventId))).ToDictionary(pair => Entries.Single(entry => entry.Value.EventId == pair.Key).Key, pair => pair.Value);
        }
    }

    private async Task<AdminPerson> PersonAsync() => await AdminPerson.CreateAsync(platform, View);

    private static string[] DescriptionsOf(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(item => item.StringProperty("actionDescription")!).Order(StringComparer.Ordinal)];

    private async Task<string[]> SeenAsync(World world, AdminPerson person) =>
        DescriptionsOf(await AuditProbe.ReadAsync(platform, AuditProbe.ListOf(world.Entity), person.Token));

    // ---- The list ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Each_person_sees_exactly_what_their_companies_and_branches_allow()
    {
        var world = new World();
        await world.SeedAsync(platform);

        var everyCompany = (await PersonAsync()).UseEveryCompany();
        var companyA = (await PersonAsync()).UseCompany(world.A);
        var branchA1 = (await PersonAsync()).UseCompany(world.A, allBranches: false, world.A1);
        var both = (await PersonAsync()).UseCompany(world.A).UseCompany(world.B, allBranches: false, world.B1);
        var companyBWithNoBranch = (await PersonAsync()).UseCompany(world.B, allBranches: false);
        var nothing = await PersonAsync();

        (await SeenAsync(world, everyCompany)).ShouldBe(["a", "a1", "a2", "b", "b1", "none"]);
        (await SeenAsync(world, companyA)).ShouldBe(["a", "a1", "a2", "none"]);
        (await SeenAsync(world, branchA1)).ShouldBe(["a", "a1", "none"]);
        (await SeenAsync(world, both)).ShouldBe(["a", "a1", "a2", "b", "b1", "none"]);
        (await SeenAsync(world, companyBWithNoBranch)).ShouldBe(["b", "none"]);
        (await SeenAsync(world, nothing)).ShouldBe(["none"]);
    }

    [Fact]
    public async Task A_filter_can_only_narrow_what_the_person_sees_never_widen_it()
    {
        var world = new World();
        await world.SeedAsync(platform);
        var branchA1 = (await PersonAsync()).UseCompany(world.A, allBranches: false, world.A1);

        async Task<string[]> WithAsync(string query) => DescriptionsOf(await AuditProbe.ReadAsync(platform, AuditProbe.ListOf(world.Entity, query), branchA1.Token));

        (await WithAsync($"companyId={world.A}")).ShouldBe(["a", "a1"]);
        (await WithAsync($"companyId={world.B}")).ShouldBeEmpty("another company's entries are not there to be asked for");
        (await WithAsync($"branchId={world.A2}")).ShouldBeEmpty("a branch they were not given");
        (await WithAsync($"branchId={world.A1}")).ShouldBe(["a1"]);
        (await WithAsync($"userId={world.User}")).ShouldBe(["a", "a1", "none"]);
        (await WithAsync("search=b1")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_company_that_is_switched_off_keeps_its_history_for_the_people_who_have_it()
    {
        var world = new World();
        await world.SeedAsync(platform);
        var person = (await PersonAsync()).UseCompany(world.A).SwitchCompanyOff(world.A);

        (await SeenAsync(world, person)).ShouldBe(["a", "a1", "a2", "none"]);
    }

    [Fact]
    public async Task A_change_of_scope_is_seen_on_the_next_request()
    {
        var world = new World();
        await world.SeedAsync(platform);
        var person = (await PersonAsync()).UseCompany(world.A, allBranches: false, world.A1);
        (await SeenAsync(world, person)).ShouldBe(["a", "a1", "none"]);

        person.AddBranch(world.A, world.A2);
        (await SeenAsync(world, person)).ShouldBe(["a", "a1", "a2", "none"]);

        person.UseCompany(world.B);
        (await SeenAsync(world, person)).ShouldBe(["a", "a1", "a2", "b", "b1", "none"], "the whole of Beta, including a branch it has since had made");

        person.RemoveCompany(world.A);
        (await SeenAsync(world, person)).ShouldBe(["b", "b1", "none"]);
    }

    // ---- One entry -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_entry_outside_the_scope_is_a_404_exactly_like_one_that_does_not_exist()
    {
        var world = new World();
        await world.SeedAsync(platform);
        var companyA = (await PersonAsync()).UseCompany(world.A);
        var branchA1 = (await PersonAsync()).UseCompany(world.A, allBranches: false, world.A1);

        foreach (var key in new[] { "none", "a", "a1", "a2" })
        {
            using var seen = await AuditProbe.GetAsync(platform, AuditProbe.DetailOf(world.Ids[key]), companyA.Token);
            seen.StatusCode.ShouldBe(HttpStatusCode.OK, key);
        }

        using var hidden = await AuditProbe.GetAsync(platform, AuditProbe.DetailOf(world.Ids["b1"]), companyA.Token);
        using var missing = await AuditProbe.GetAsync(platform, AuditProbe.DetailOf(long.MaxValue), companyA.Token);

        var hiddenProblem = await hidden.ProblemAsync(HttpStatusCode.NotFound, "activity.not_found");
        var missingProblem = await missing.ProblemAsync(HttpStatusCode.NotFound, "activity.not_found");
        hiddenProblem.StringProperty("title").ShouldBe(missingProblem.StringProperty("title"));
        hiddenProblem.StringProperty("detail").ShouldBe(missingProblem.StringProperty("detail"), "the answer does not say which it is");

        using var otherBranch = await AuditProbe.GetAsync(platform, AuditProbe.DetailOf(world.Ids["a2"]), branchA1.Token);
        await otherBranch.ProblemAsync(HttpStatusCode.NotFound, "activity.not_found");
    }

    [Fact]
    public async Task Nobody_is_ever_told_forbidden_about_an_entry()
    {
        var world = new World();
        await world.SeedAsync(platform);
        var nothing = await PersonAsync();

        foreach (var key in new[] { "a", "a1", "a2", "b", "b1" })
        {
            using var response = await AuditProbe.GetAsync(platform, AuditProbe.DetailOf(world.Ids[key]), nothing.Token);

            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, key);
        }
    }

    // ---- The history of a record ----------------------------------------------------------------------------------------

    [Fact]
    public async Task The_history_of_a_record_shows_only_the_entries_of_it_the_person_may_see()
    {
        var world = new World();
        await world.SeedAsync(platform);
        var companyA = (await PersonAsync()).UseCompany(world.A);
        var nothing = await PersonAsync();
        var everyCompany = (await PersonAsync()).UseEveryCompany();

        async Task<string[]> HistoryAsync(AdminPerson person) =>
            [.. (await AuditProbe.ReadAsync(platform, AuditProbe.HistoryOf(world.Entity, "R1"), person.Token)).EnumerateArray().Select(entry => entry.StringProperty("actionDescription")!)];

        (await HistoryAsync(everyCompany)).ShouldBe(["none", "a", "a1", "a2", "b", "b1"], "oldest first");
        (await HistoryAsync(companyA)).ShouldBe(["none", "a", "a1", "a2"]);
        (await HistoryAsync(nothing)).ShouldBe(["none"]);
    }

    [Fact]
    public async Task A_record_all_of_whose_entries_are_outside_the_scope_has_no_history_to_the_person()
    {
        var entity = AuditProbe.NewEntity("Hidden");
        var company = AuditProbe.NewUserId();
        await AuditProbe.IngestAsync(platform,
            new ProbeEntry { EntityName = entity, RecordId = "7", CompanyId = company },
            new ProbeEntry { EntityName = entity, RecordId = "7", CompanyId = company, BranchId = company + 1, OccurredAt = T0.AddMinutes(1) });
        var stranger = (await PersonAsync()).UseCompany(company + 500);
        var insider = (await PersonAsync()).UseCompany(company);

        using var hidden = await AuditProbe.GetAsync(platform, AuditProbe.HistoryOf(entity, "7"), stranger.Token);
        using var missing = await AuditProbe.GetAsync(platform, AuditProbe.HistoryOf(entity, "8"), stranger.Token);
        using var seen = await AuditProbe.GetAsync(platform, AuditProbe.HistoryOf(entity, "7"), insider.Token);

        await hidden.ProblemAsync(HttpStatusCode.NotFound, "activity.not_found");
        await missing.ProblemAsync(HttpStatusCode.NotFound, "activity.not_found");
        seen.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- What a person did ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_a_person_did_is_limited_to_what_the_viewer_may_see_of_it()
    {
        var world = new World();
        await world.SeedAsync(platform);
        var branchA1 = (await PersonAsync()).UseCompany(world.A, allBranches: false, world.A1);
        var everyCompany = (await PersonAsync()).UseEveryCompany();

        var everything = DescriptionsOf(await AuditProbe.ReadAsync(platform, AuditProbe.OfUser(world.User, $"entity={world.Entity}"), everyCompany.Token));
        var limited = DescriptionsOf(await AuditProbe.ReadAsync(platform, AuditProbe.OfUser(world.User, $"entity={world.Entity}"), branchA1.Token));

        everything.ShouldBe(["a", "a1", "a2", "b", "b1", "none"]);
        limited.ShouldBe(["a", "a1", "none"]);
    }

    // ---- What is not company data at all -----------------------------------------------------------------------------------

    [Fact]
    public async Task The_sources_and_the_meta_say_the_same_to_everybody()
    {
        var everyCompany = (await PersonAsync()).UseEveryCompany();
        var nothing = await PersonAsync();

        foreach (var path in new[] { $"{AuditProbe.BasePath}/sources", $"{AuditProbe.BasePath}/meta" })
        {
            var a = await AuditProbe.ReadAsync(platform, path, everyCompany.Token);
            var b = await AuditProbe.ReadAsync(platform, path, nothing.Token);

            b.GetRawText().ShouldBe(a.GetRawText(), path);
        }
    }

    // ---- With the real Identity -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task With_the_real_identity_a_person_given_one_branch_of_one_company_sees_that_and_nothing_of_the_other_company()
    {
        var world = new World();
        var companyA = await TestAccounts.CreateCompanyAsync(platform, name: "Scope Acme");
        var companyB = await TestAccounts.CreateCompanyAsync(platform, name: "Scope Beta");
        var branchA1 = await TestAccounts.CreateBranchAsync(platform, companyA, name: "Acme Main");
        var branchA2 = await TestAccounts.CreateBranchAsync(platform, companyA, name: "Acme North");
        var branchB1 = await TestAccounts.CreateBranchAsync(platform, companyB, name: "Beta Main");

        var entries = new[]
        {
            new ProbeEntry { EntityName = world.Entity, ActionDescription = "none", OccurredAt = T0 },
            new ProbeEntry { EntityName = world.Entity, ActionDescription = "a", CompanyId = companyA, OccurredAt = T0.AddMinutes(1) },
            new ProbeEntry { EntityName = world.Entity, ActionDescription = "a1", CompanyId = companyA, BranchId = branchA1, OccurredAt = T0.AddMinutes(2) },
            new ProbeEntry { EntityName = world.Entity, ActionDescription = "a2", CompanyId = companyA, BranchId = branchA2, OccurredAt = T0.AddMinutes(3) },
            new ProbeEntry { EntityName = world.Entity, ActionDescription = "b", CompanyId = companyB, OccurredAt = T0.AddMinutes(4) },
            new ProbeEntry { EntityName = world.Entity, ActionDescription = "b1", CompanyId = companyB, BranchId = branchB1, OccurredAt = T0.AddMinutes(5) },
        };
        await AuditProbe.IngestAsync(platform, entries);

        // Somebody who may open the log, and has been given Acme's main branch only.
        var role = await TestAccounts.CreateRoleAsync(platform.Identity.Services, (PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.Page, "view"));
        var person = await TestAccounts.CreateUserAsync(platform.Identity.Services, roleCodes: role);
        await TestAccounts.GiveAccessAsync(platform.Identity.Services, person.Id, companyA, branchA1);
        var signedIn = await Visitor.SignInAsync(platform, person);

        var restricted = DescriptionsOf(await AuditProbe.ReadAsync(platform, AuditProbe.ListOf(world.Entity), signedIn.AccessToken));
        restricted.ShouldBe(["a", "a1", "none"]);

        // Given the whole company, they see its other branch too; and the second company is still not theirs.
        await TestAccounts.GiveAccessAsync(platform.Identity.Services, person.Id, companyA);
        await WaitForAsync(async () => DescriptionsOf(await AuditProbe.ReadAsync(platform, AuditProbe.ListOf(world.Entity), signedIn.AccessToken)).Contains("a2"));
        DescriptionsOf(await AuditProbe.ReadAsync(platform, AuditProbe.ListOf(world.Entity), signedIn.AccessToken)).ShouldBe(["a", "a1", "a2", "none"]);

        // The first administrator may use every company.
        var admin = await UsersTestKit.AdministratorAsync(platform);
        DescriptionsOf(await AuditProbe.ReadAsync(platform, AuditProbe.ListOf(world.Entity), admin.AccessToken)).ShouldBe(["a", "a1", "a2", "b", "b1", "none"]);
    }

    /// <summary>A change of access reaches the other services within seconds, by the change feed; this waits for it, up to a limit.</summary>
    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(15))
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100, Ct);
        }
    }
}
