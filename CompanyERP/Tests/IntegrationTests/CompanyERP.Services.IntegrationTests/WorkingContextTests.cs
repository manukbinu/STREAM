using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>/api/v1/me/working-context</c>: what a signed-in person works in (a company and a branch), what they may choose from, and the choice they make, which is
/// remembered per person and company and written once to the activity log. Real HTTP, real tokens, the real database. The person's scope (which companies and
/// branches they may use) is given by the tests, so every rule of the resolution is tried against exactly the situation it is about.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class WorkingContextTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/me/working-context";

    /// <summary>Two companies with two branches each, made by somebody who manages them; the people of a test are given a share of them.</summary>
    private sealed record World(AdminPerson Maker, JsonElement A, JsonElement B, JsonElement A1, JsonElement A2, JsonElement B1, JsonElement B2);

    private async Task<World> WorldAsync()
    {
        var maker = await AdminPerson.ManagerAsync(platform);
        var a = await maker.MakeCompanyAsync(name: AdminNames.Name("Alpha"));
        var b = await maker.MakeCompanyAsync(name: AdminNames.Name("Beta"));
        maker.UseCompany(a.Id()).UseCompany(b.Id());

        return new World(
            maker,
            a,
            b,
            await maker.MakeBranchAsync(a.Id(), name: AdminNames.Name("A one")),
            await maker.MakeBranchAsync(a.Id(), name: AdminNames.Name("A two")),
            await maker.MakeBranchAsync(b.Id(), name: AdminNames.Name("B one")),
            await maker.MakeBranchAsync(b.Id(), name: AdminNames.Name("B two")));
    }

    /// <summary>A person with no permission at all, who may use both companies and every branch of each.</summary>
    private async Task<AdminPerson> EveryoneOfAsync(World world)
    {
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), true, world.A1.Id(), world.A2.Id());
        person.UseCompany(world.B.Id(), true, world.B1.Id(), world.B2.Id());
        return person;
    }

    private static async Task<JsonElement> ContextAsync(AdminPerson person)
    {
        using var response = await person.GetAsync(Url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> ChooseAsync(AdminPerson person, object body)
    {
        using var response = await person.PutAsync(Url, body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static long? CompanyOf(JsonElement context) => RefId(context.GetProperty("current"), "company");

    private static long? BranchOf(JsonElement context) => RefId(context.GetProperty("current"), "branch");

    private static long? RefId(JsonElement parent, string name) => parent.GetProperty(name) is { ValueKind: JsonValueKind.Object } reference ? reference.Id() : null;

    private static string[] Missing(JsonElement context) => [.. context.GetProperty("missing").EnumerateArray().Select(word => word.GetString()!)];

    private static long[] Offered(JsonElement context) => [.. context.GetProperty("companies").EnumerateArray().Select(company => company.Id())];

    private static async Task<List<string[]>> RowsOfAsync(AdminPerson person) =>
        await AdminDb.RowsAsync(
            """
            SELECT working_company_id, last_branch_id, last_financial_period_id, to_char(used_at AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US"Z"')
            FROM administration.user_working_contexts WHERE user_id = @user AND is_deleted = false ORDER BY used_at
            """,
            ("user", person.UserId));

    /// <summary>A change of the working context is one entry, named after the outermost value that changed.</summary>
    private static readonly string[] ContextChangeTypes = ["ChangeActiveCompany", "ChangeActiveBranch", "ChangeActiveFinancialPeriod"];

    private async Task<List<LogEntry>> EntriesAsync(AdminPerson person)
    {
        await platform.FlushOutboxesAsync();
        return await AdminLog.OfTypesByAsync(ContextChangeTypes, person.UserId);
    }

    // --- who may ask ----------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/options?companyId=1")]
    [InlineData("PUT", "")]
    public async Task Without_signing_in_every_endpoint_is_a_401_the_application_can_recognise(string method, string path)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), Url + path);
        if (method == "PUT")
        {
            request.Content = new StringContent("""{"companyId":1}""", System.Text.Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task Any_signed_in_person_may_ask_and_choose_with_no_permission_at_all()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);

        (await person.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await person.GetAsync($"{Url}/options?companyId={world.A.Id()}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await person.PutAsync(Url, new { companyId = world.A.Id() })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("GET", "/api/v1/me/working-context")]
    [InlineData("GET", "/api/v1/me/working-context/options?companyId=1")]
    [InlineData("PUT", "/api/v1/me/working-context")]
    [InlineData("GET", "/api/v1/administration/companies")]
    public async Task While_a_password_change_is_still_required_every_endpoint_is_refused_and_nothing_is_remembered(string method, string path)
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        person.Allow(AdminPerson.CompanyManager).MustChangePassword();

        using var response = await person.SendAsync(new HttpMethod(method), path, method == "PUT" ? new { companyId = world.A.Id(), branchId = world.A1.Id() } : null);

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.password_change_required");
        (await RowsOfAsync(person)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_working_context_headers_are_never_read_so_a_tab_whose_remembered_context_has_gone_bad_can_repair_it()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        var stale = new Dictionary<string, string> { ["X-Company-Id"] = "987654321", ["X-Branch-Id"] = "123456789", ["X-Financial-Period-Id"] = "not a number" };

        using var read = await person.SendAsync(HttpMethod.Get, Url, headers: stale);
        using var options = await person.SendAsync(HttpMethod.Get, $"{Url}/options?companyId={world.A.Id()}", headers: stale);
        using var choose = await person.SendAsync(HttpMethod.Put, Url, new { companyId = world.A.Id(), branchId = world.A1.Id() }, headers: stale);

        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        options.StatusCode.ShouldBe(HttpStatusCode.OK);
        choose.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // --- what the person works in --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_who_may_use_no_company_gets_nothing_and_is_told_a_company_is_missing()
    {
        var person = await AdminPerson.CreateAsync(platform);

        var context = await ContextAsync(person);

        context.PropertyNames().ShouldBe(["current", "missing", "companies"], ignoreOrder: true);
        context.GetProperty("current").PropertyNames().ShouldBe(["company", "branch", "financialYear", "financialPeriod"], ignoreOrder: true);
        context.GetProperty("current").IsNull("company").ShouldBeTrue();
        context.GetProperty("current").IsNull("branch").ShouldBeTrue();
        context.GetProperty("current").IsNull("financialYear").ShouldBeTrue();
        context.GetProperty("current").IsNull("financialPeriod").ShouldBeTrue();
        Missing(context).ShouldBe(["company"]);
        context.GetProperty("companies").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_person_with_one_company_and_one_branch_starts_in_them_and_misses_nothing()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), allBranches: false, world.A1.Id());

        var context = await ContextAsync(person);

        CompanyOf(context).ShouldBe(world.A.Id());
        BranchOf(context).ShouldBe(world.A1.Id());
        Missing(context).ShouldBeEmpty();

        var company = context.GetProperty("current").GetProperty("company");
        company.PropertyNames().ShouldBe(["id", "code", "name"], ignoreOrder: true);
        company.Text("code").ShouldBe(world.A.Text("code"));
        company.Text("name").ShouldBe(world.A.Text("name"));
        var branch = context.GetProperty("current").GetProperty("branch");
        branch.PropertyNames().ShouldBe(["id", "code", "name"], ignoreOrder: true);
        branch.Text("code").ShouldBe(world.A1.Text("code"));
        Offered(context).ShouldBe([world.A.Id()]);
    }

    [Fact]
    public async Task A_person_with_one_company_and_several_branches_is_told_a_branch_is_missing()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), true, world.A1.Id(), world.A2.Id());

        var context = await ContextAsync(person);

        CompanyOf(context).ShouldBe(world.A.Id());
        BranchOf(context).ShouldBeNull();
        Missing(context).ShouldBe(["branch"]);
    }

    [Fact]
    public async Task A_person_with_several_companies_and_nothing_to_go_on_is_told_a_company_is_missing_and_is_offered_them_by_name()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);

        var context = await ContextAsync(person);

        CompanyOf(context).ShouldBeNull();
        BranchOf(context).ShouldBeNull();
        Missing(context).ShouldBe(["company"], "with no company there is nothing to say about a branch yet");
        Offered(context).ShouldBe([world.A.Id(), world.B.Id()], "Alpha before Beta");
    }

    [Fact]
    public async Task The_default_company_and_branch_are_where_a_person_starts_when_they_have_chosen_nothing()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        person.Default(world.B.Id(), world.B2.Id());

        var context = await ContextAsync(person);

        CompanyOf(context).ShouldBe(world.B.Id());
        BranchOf(context).ShouldBe(world.B2.Id());
        Missing(context).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_default_branch_of_another_company_is_not_a_branch_here()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        person.Default(world.A.Id(), world.B1.Id());

        var context = await ContextAsync(person);

        CompanyOf(context).ShouldBe(world.A.Id());
        BranchOf(context).ShouldBeNull("the default branch is not one of this company's");
        Missing(context).ShouldBe(["branch"]);
    }

    [Fact]
    public async Task What_a_person_chose_last_wins_over_the_default_and_survives_every_later_call()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        person.Default(world.A.Id(), world.A1.Id());
        await ChooseAsync(person, new { companyId = world.B.Id(), branchId = world.B2.Id() });

        for (var call = 0; call < 3; call++)
        {
            var context = await ContextAsync(person);

            CompanyOf(context).ShouldBe(world.B.Id());
            BranchOf(context).ShouldBe(world.B2.Id());
        }
    }

    [Fact]
    public async Task What_a_person_chose_is_theirs_alone()
    {
        var world = await WorldAsync();
        var first = await EveryoneOfAsync(world);
        var second = await EveryoneOfAsync(world);
        await ChooseAsync(first, new { companyId = world.B.Id(), branchId = world.B1.Id() });

        CompanyOf(await ContextAsync(second)).ShouldBeNull("somebody else's choice is nothing to them");
        (await RowsOfAsync(second)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Switching_back_to_a_company_restores_the_branch_used_there()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A2.Id() });
        await ChooseAsync(person, new { companyId = world.B.Id(), branchId = world.B1.Id() });

        var back = await ChooseAsync(person, new { companyId = world.A.Id() });

        CompanyOf(back).ShouldBe(world.A.Id());
        BranchOf(back).ShouldBe(world.A2.Id(), "the branch they used in this company, not the one they used last anywhere");
        Missing(back).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_company_chosen_last_that_is_no_longer_usable_is_skipped_for_the_default()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        person.Default(world.A.Id(), world.A1.Id());
        await ChooseAsync(person, new { companyId = world.B.Id(), branchId = world.B1.Id() });

        person.SwitchCompanyOff(world.B.Id());

        var context = await ContextAsync(person);
        CompanyOf(context).ShouldBe(world.A.Id());
        BranchOf(context).ShouldBe(world.A1.Id());
        Offered(context).ShouldBe([world.A.Id()], "a company that is switched off is not one to choose");
    }

    [Fact]
    public async Task A_branch_chosen_last_that_the_person_may_no_longer_use_is_skipped_for_the_default_and_then_the_only_one()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), allBranches: false, world.A1.Id(), world.A2.Id());
        person.Default(world.A.Id(), world.A1.Id());
        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A2.Id() });

        person.RemoveBranch(world.A.Id(), world.A2.Id());
        BranchOf(await ContextAsync(person)).ShouldBe(world.A1.Id(), "the default, since the one used last is gone");

        person.Default(null, null);
        BranchOf(await ContextAsync(person)).ShouldBe(world.A1.Id(), "the only branch left");
    }

    [Fact]
    public async Task A_company_that_is_switched_off_or_deleted_here_is_not_offered_even_if_identitys_copy_has_not_caught_up()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        person.Default(world.A.Id(), world.A1.Id());

        (await world.Maker.PostAsync($"/api/v1/administration/companies/{world.A.Id()}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // The person's scope still says Alpha is usable; Alpha's own row says it is not.
        var context = await ContextAsync(person);

        Offered(context).ShouldBe([world.B.Id()]);
        CompanyOf(context).ShouldBe(world.B.Id(), "the only company left to choose is where they start");
    }

    [Fact]
    public async Task A_branch_that_is_switched_off_here_is_not_chosen_even_if_identitys_copy_has_not_caught_up()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), allBranches: false, world.A1.Id());
        (await world.Maker.PostAsync($"/api/v1/administration/branches/{world.A1.Id()}/deactivate", company: world.A.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);

        var context = await ContextAsync(person);

        CompanyOf(context).ShouldBe(world.A.Id());
        BranchOf(context).ShouldBeNull();
        Missing(context).ShouldBe(["branch"]);
    }

    [Fact]
    public async Task Asking_changes_nothing_and_writes_nothing_to_the_log()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        person.Default(world.A.Id(), world.A1.Id());

        for (var call = 0; call < 3; call++)
        {
            await ContextAsync(person);
            (await person.GetAsync($"{Url}/options?companyId={world.A.Id()}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await RowsOfAsync(person)).ShouldBeEmpty("restoring a start is not a choice, so nothing is remembered");
        (await EntriesAsync(person)).ShouldBeEmpty();
    }

    // --- what can be chosen ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_options_of_a_company_are_the_branches_the_person_may_use_there_by_name()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), true, world.A1.Id(), world.A2.Id());
        person.UseCompany(world.B.Id(), allBranches: false, world.B1.Id());

        using var inA = await person.GetAsync($"{Url}/options?companyId={world.A.Id()}");
        using var inB = await person.GetAsync($"{Url}/options?companyId={world.B.Id()}");

        inA.StatusCode.ShouldBe(HttpStatusCode.OK);
        var options = await inA.ReadJsonAsync();
        options.PropertyNames().ShouldBe(["company", "branches", "years", "periods"], ignoreOrder: true);
        options.GetProperty("company").Id().ShouldBe(world.A.Id());
        options.GetProperty("company").PropertyNames().ShouldBe(["id", "code", "name"], ignoreOrder: true);
        options.GetProperty("branches").EnumerateArray().Select(branch => branch.Id()).ShouldBe([world.A1.Id(), world.A2.Id()]);
        options.GetProperty("branches")[0].PropertyNames().ShouldBe(["id", "code", "name"], ignoreOrder: true);
        options.GetProperty("years").GetArrayLength().ShouldBe(0, "these companies have no financial years");
        options.GetProperty("periods").GetArrayLength().ShouldBe(0);

        (await inB.ReadJsonAsync()).GetProperty("branches").EnumerateArray().Select(branch => branch.Id()).ShouldBe([world.B1.Id()], "only the one they were assigned");
    }

    [Fact]
    public async Task The_options_leave_out_branches_that_are_switched_off_deleted_or_not_the_persons()
    {
        var world = await WorldAsync();
        var third = await world.Maker.MakeBranchAsync(world.A.Id(), name: AdminNames.Name("A three"));
        var fourth = await world.Maker.MakeBranchAsync(world.A.Id(), name: AdminNames.Name("A four"));
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), true, world.A1.Id(), world.A2.Id(), third.Id(), fourth.Id());

        (await world.Maker.PostAsync($"/api/v1/administration/branches/{world.A2.Id()}/deactivate", company: world.A.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await world.Maker.DeleteAsync($"/api/v1/administration/branches/{third.Id()}", company: world.A.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        person.AddBranch(world.A.Id(), fourth.Id(), usable: false);

        using var response = await person.GetAsync($"{Url}/options?companyId={world.A.Id()}");

        (await response.ReadJsonAsync()).GetProperty("branches").EnumerateArray().Select(branch => branch.Id()).ShouldBe([world.A1.Id()]);
    }

    [Fact]
    public async Task The_options_of_a_company_the_person_may_not_use_are_a_403_whether_or_not_it_exists()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), true, world.A1.Id(), world.A2.Id());
        person.UseCompany(world.B.Id(), true, world.B1.Id(), world.B2.Id());
        person.SwitchCompanyOff(world.B.Id());

        using var notTheirs = await (await AdminPerson.CreateAsync(platform)).GetAsync($"{Url}/options?companyId={world.A.Id()}");
        using var off = await person.GetAsync($"{Url}/options?companyId={world.B.Id()}");
        using var missing = await person.GetAsync($"{Url}/options?companyId=987654321");

        foreach (var response in new[] { notTheirs, off, missing })
        {
            await response.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("?companyId=0")]
    [InlineData("?companyId=-4")]
    public async Task The_options_need_a_company(string query)
    {
        var person = await AdminPerson.CreateAsync(platform);

        using var response = await person.GetAsync($"{Url}/options{query}");

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("companyId").ShouldBe(["Choose a company."]);
    }

    // --- choosing -----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_choice_is_answered_with_the_context_that_results_and_is_remembered_for_the_person_and_company()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);

        var context = await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A2.Id() });

        context.PropertyNames().ShouldBe(["current", "missing", "companies"], ignoreOrder: true);
        CompanyOf(context).ShouldBe(world.A.Id());
        BranchOf(context).ShouldBe(world.A2.Id());
        Missing(context).ShouldBeEmpty();
        Offered(context).ShouldBe([world.A.Id(), world.B.Id()]);

        var row = (await RowsOfAsync(person)).ShouldHaveSingleItem();
        row[0].ShouldBe(world.A.Id().ToString(CultureInfo.InvariantCulture));
        row[1].ShouldBe(world.A2.Id().ToString(CultureInfo.InvariantCulture));
        row[2].ShouldBeEmpty("the company has no period to choose, so none is remembered");
        DateTimeOffset.Parse(row[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ShouldBe(TimeProvider.System.GetUtcNow(), TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task A_branch_left_out_is_settled_by_the_same_rule_as_at_sign_in()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), allBranches: false, world.A1.Id());
        person.UseCompany(world.B.Id(), true, world.B1.Id(), world.B2.Id());

        var onlyBranch = await ChooseAsync(person, new { companyId = world.A.Id() });
        var noneToPick = await ChooseAsync(person, new { companyId = world.B.Id() });

        BranchOf(onlyBranch).ShouldBe(world.A1.Id());
        Missing(onlyBranch).ShouldBeEmpty();
        CompanyOf(noneToPick).ShouldBe(world.B.Id());
        BranchOf(noneToPick).ShouldBeNull();
        Missing(noneToPick).ShouldBe(["branch"]);

        var rows = await RowsOfAsync(person);
        rows.Count.ShouldBe(2);
        rows[1][1].ShouldBeEmpty("nothing to remember when no branch could be settled");
    }

    [Fact]
    public async Task Choosing_the_same_thing_again_changes_nothing_and_adds_no_entry()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);

        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A1.Id() });
        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A1.Id() });
        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A1.Id() });

        (await RowsOfAsync(person)).Count.ShouldBe(1, "a person has one row per company, however often they choose it");
        (await EntriesAsync(person)).Count.ShouldBe(1, "only what changed is news");
    }

    [Fact]
    public async Task Each_real_change_is_one_entry_that_says_from_what_to_what_with_the_names()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);

        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A1.Id() });
        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A2.Id() });
        await ChooseAsync(person, new { companyId = world.B.Id(), branchId = world.B1.Id() });
        await ChooseAsync(person, new { companyId = world.A.Id() });

        var entries = await EntriesAsync(person);

        entries.Count.ShouldBe(4);
        entries.ShouldAllBe(entry => entry.UserId == person.UserId && entry.Module == "Administration" && entry.Section == "Basic");
        entries.ShouldAllBe(entry => entry.FinancialPeriodId == null, "these companies have no period to choose");

        // One entry per action, named after the outermost value that changed: the company first, then the branch.
        entries.Select(entry => entry.Type).ShouldBe(["ChangeActiveCompany", "ChangeActiveBranch", "ChangeActiveCompany", "ChangeActiveCompany"]);

        // The first choice: from nothing.
        entries[0].Old.ShouldBeNull();
        entries[0].New!.Value.PropertyNames().ShouldBe(["companyId", "branchId", "financialPeriodId"], ignoreOrder: true);
        entries[0].New!.Value.GetProperty("companyId").GetInt64().ShouldBe(world.A.Id());
        entries[0].New!.Value.GetProperty("branchId").GetInt64().ShouldBe(world.A1.Id());
        entries[0].New!.Value.IsNull("financialPeriodId").ShouldBeTrue();
        entries[0].Description.ShouldBe($"Chose the working context '{world.A.Text("name")}' / '{world.A1.Text("name")}'");
        entries[0].CompanyId.ShouldBe(world.A.Id());
        entries[0].BranchId.ShouldBe(world.A1.Id());
        entries[0].Metadata!.Value.GetProperty("new").StringProperty("company").ShouldBe(world.A.Text("name"));
        entries[0].Metadata!.Value.GetProperty("new").StringProperty("branch").ShouldBe(world.A1.Text("name"));

        // The same company, another branch.
        entries[1].Old!.Value.GetProperty("branchId").GetInt64().ShouldBe(world.A1.Id());
        entries[1].New!.Value.GetProperty("branchId").GetInt64().ShouldBe(world.A2.Id());
        entries[1].Description.ShouldBe($"Changed the working context from '{world.A.Text("name")}' / '{world.A1.Text("name")}' to '{world.A.Text("name")}' / '{world.A2.Text("name")}'");

        // Another company.
        entries[2].Old!.Value.GetProperty("companyId").GetInt64().ShouldBe(world.A.Id());
        entries[2].New!.Value.GetProperty("companyId").GetInt64().ShouldBe(world.B.Id());
        entries[2].CompanyId.ShouldBe(world.B.Id(), "the entry is filed under the context they moved to");
        entries[2].BranchId.ShouldBe(world.B1.Id());
        entries[2].Metadata!.Value.GetProperty("old").StringProperty("company").ShouldBe(world.A.Text("name"));
        entries[2].Metadata!.Value.GetProperty("old").StringProperty("branch").ShouldBe(world.A2.Text("name"));
        entries[2].Metadata!.Value.GetProperty("new").StringProperty("company").ShouldBe(world.B.Text("name"));

        // Back to the first company: its branch is the one used there last.
        entries[3].New!.Value.GetProperty("companyId").GetInt64().ShouldBe(world.A.Id());
        entries[3].New!.Value.GetProperty("branchId").GetInt64().ShouldBe(world.A2.Id());
    }

    [Fact]
    public async Task A_choice_that_was_refused_leaves_nothing_remembered_and_nothing_in_the_log()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), allBranches: false, world.A1.Id());

        using var company = await person.PutAsync(Url, new { companyId = world.B.Id() });
        using var branch = await person.PutAsync(Url, new { companyId = world.A.Id(), branchId = world.A2.Id() });
        using var period = await person.PutAsync(Url, new { companyId = world.A.Id(), branchId = world.A1.Id(), financialPeriodId = 1052 });

        await company.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        await branch.ProblemAsync(HttpStatusCode.Forbidden, "context.branch_not_authorized");
        await period.ProblemAsync(HttpStatusCode.UnprocessableEntity, "context.period_unavailable");

        (await RowsOfAsync(person)).ShouldBeEmpty();
        (await EntriesAsync(person)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_company_that_does_not_exist_or_is_switched_off_is_refused_the_same_way_as_one_that_is_not_theirs()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        person.SwitchCompanyOff(world.B.Id());

        using var missing = await person.PutAsync(Url, new { companyId = 987_654_321 });
        using var off = await person.PutAsync(Url, new { companyId = world.B.Id() });

        await missing.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        await off.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
    }

    [Fact]
    public async Task A_company_that_is_deactivated_here_is_refused_even_if_identitys_copy_has_not_caught_up()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        (await world.Maker.PostAsync($"/api/v1/administration/companies/{world.B.Id()}/deactivate")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await person.PutAsync(Url, new { companyId = world.B.Id() });

        await response.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        (await RowsOfAsync(person)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_branch_that_is_not_one_of_the_companys_the_person_may_use_is_refused_whatever_the_reason()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), allBranches: false, world.A1.Id(), world.A2.Id());
        person.UseCompany(world.B.Id(), true, world.B1.Id(), world.B2.Id());
        person.AddBranch(world.A.Id(), world.A2.Id(), usable: false);

        foreach (var branchId in new long[] { world.B1.Id(), world.A2.Id(), 987_654_321 })
        {
            using var response = await person.PutAsync(Url, new { companyId = world.A.Id(), branchId });

            await response.ProblemAsync(HttpStatusCode.Forbidden, "context.branch_not_authorized");
        }

        (await RowsOfAsync(person)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_branch_that_is_deactivated_here_is_refused_even_if_identitys_copy_has_not_caught_up()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        (await world.Maker.PostAsync($"/api/v1/administration/branches/{world.A2.Id()}/deactivate", company: world.A.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await person.PutAsync(Url, new { companyId = world.A.Id(), branchId = world.A2.Id() });

        await response.ProblemAsync(HttpStatusCode.Forbidden, "context.branch_not_authorized");
    }

    [Fact]
    public async Task The_checks_are_made_in_the_order_company_branch_period()
    {
        var world = await WorldAsync();
        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(world.A.Id(), allBranches: false, world.A1.Id());

        using var allWrong = await person.PutAsync(Url, new { companyId = world.B.Id(), branchId = world.B1.Id(), financialPeriodId = 7 });
        using var branchAndPeriod = await person.PutAsync(Url, new { companyId = world.A.Id(), branchId = world.A2.Id(), financialPeriodId = 7 });

        await allWrong.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        await branchAndPeriod.ProblemAsync(HttpStatusCode.Forbidden, "context.branch_not_authorized");
    }

    [Theory]
    [InlineData("{}", "companyId", "Choose a company.")]
    [InlineData("""{"companyId":0}""", "companyId", "Choose a company.")]
    [InlineData("""{"companyId":-3}""", "companyId", "Choose a company.")]
    [InlineData("""{"companyId":1,"branchId":0}""", "branchId", "Choose a branch.")]
    [InlineData("""{"companyId":1,"branchId":-2}""", "branchId", "Choose a branch.")]
    [InlineData("""{"companyId":1,"financialPeriodId":0}""", "financialPeriodId", "Choose a financial period.")]
    public async Task A_choice_that_is_not_even_a_choice_is_a_400_on_the_field(string body, string field, string message)
    {
        var person = await AdminPerson.CreateAsync(platform);

        using var response = await person.PutAsync(Url, body);

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors(field).ShouldBe([message]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("[1]")]
    [InlineData("""{"companyId":"abc"}""")]
    public async Task A_body_that_is_not_a_choice_is_a_400_problem(string body)
    {
        var person = await AdminPerson.CreateAsync(platform);

        using var response = await person.PutAsync(Url, body);

        await response.ProblemAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_period_that_is_not_one_of_the_companys_is_refused_whatever_id_is_sent()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);

        foreach (var period in new long[] { 1, 1052, 999_999_999 })
        {
            using var response = await person.PutAsync(Url, new { companyId = world.A.Id(), branchId = world.A1.Id(), financialPeriodId = period });

            var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "context.period_unavailable");
            problem.Text("detail").ShouldBe("The selected financial period is not available for this company. Select another period.");
        }
    }

    [Fact]
    public async Task Only_a_choice_that_changes_something_is_logged_and_a_second_person_is_logged_separately()
    {
        var world = await WorldAsync();
        var one = await EveryoneOfAsync(world);
        var two = await EveryoneOfAsync(world);

        await ChooseAsync(one, new { companyId = world.A.Id(), branchId = world.A1.Id() });
        await ChooseAsync(two, new { companyId = world.A.Id(), branchId = world.A1.Id() });
        await ChooseAsync(two, new { companyId = world.A.Id(), branchId = world.A1.Id() });

        (await EntriesAsync(one)).Count.ShouldBe(1);
        (await EntriesAsync(two)).Count.ShouldBe(1, "the second person's choice is theirs, and is news to them even though somebody else made it first");
        (await EntriesAsync(two))[0].Old.ShouldBeNull();
    }

    [Fact]
    public async Task The_first_choices_of_one_person_made_at_once_leave_one_row_and_one_entry()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var response = await person.PutAsync(Url, new { companyId = world.A.Id(), branchId = world.A1.Id() });
            return response.StatusCode;
        }));

        answers.ShouldAllBe(status => status == HttpStatusCode.OK, "a race to make the first row is nobody's error");
        (await RowsOfAsync(person)).Count.ShouldBe(1);
        (await EntriesAsync(person)).Count.ShouldBe(1, "the attempts that lost left nothing behind");
    }

    [Fact]
    public async Task A_deleted_row_of_what_was_remembered_is_forgotten_and_a_new_choice_makes_a_new_row()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A1.Id() });
        await AdminDb.ExecuteAsync("UPDATE administration.user_working_contexts SET is_deleted = true WHERE user_id = @user", ("user", person.UserId));

        CompanyOf(await ContextAsync(person)).ShouldBeNull("what was forgotten is not where they start");

        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A1.Id() });
        (await RowsOfAsync(person)).Count.ShouldBe(1);
        (await AdminDb.RowsAsync("SELECT count(*) FROM administration.user_working_contexts WHERE user_id = @user", ("user", person.UserId)))[0][0].ShouldBe("2");
    }

    [Fact]
    public async Task What_is_remembered_cannot_name_a_branch_of_another_company()
    {
        var world = await WorldAsync();
        var person = await EveryoneOfAsync(world);
        await ChooseAsync(person, new { companyId = world.A.Id(), branchId = world.A1.Id() });

        // The database itself refuses: a row's remembered branch is a branch of its remembered company, whatever wrote it.
        var refusal = await Should.ThrowAsync<Npgsql.PostgresException>(() => AdminDb.ExecuteAsync(
            "UPDATE administration.user_working_contexts SET last_branch_id = @branch WHERE user_id = @user",
            ("branch", world.B1.Id()),
            ("user", person.UserId)));

        refusal.SqlState.ShouldBe("23503");
    }
}
