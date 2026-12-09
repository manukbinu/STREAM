using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The working context with a financial year and period (<c>/api/v1/me/working-context</c>): what can be chosen (the years and periods that are switched on and not drafts, a
/// Closed or Locked one too, to read), what a person starts in (the period they used there, else the Open period that holds today in the company's time zone, else the latest
/// Open one, else the latest that can be chosen), what a choice must be (a period of the company that can be chosen, or 422), what is remembered, and the one entry each
/// real change leaves in the activity log, named after the outermost value that changed. Real HTTP, real tokens, the real database; the person's scope is given by the tests.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class WorkingContextPeriodTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/me/working-context";

    /// <summary>The moment now in UTC, from the clock the service itself uses (the tests do not move it), so "today" is what the service will say it is.</summary>
    private static DateTime Today => TimeProvider.System.GetUtcNow().UtcDateTime;

    private static readonly string[] PeriodFields = ["id", "code", "name", "yearId", "startDate", "endDate", "status"];

    private sealed record World(AdminPerson Maker, AdminPerson Person, JsonElement Company, JsonElement Branch, JsonElement Year);

    /// <summary>
    /// A company (with a time zone if asked) with one branch, and a person who may use both; a financial year of the current calendar year whose periods are monthly, left as
    /// Drafts unless <paramref name="open"/> says the year and every period are Open.
    /// </summary>
    private async Task<World> WorldAsync(string? timeZone = null, bool open = true, int? calendarYear = null)
    {
        var maker = await FinancialManagerAsync(platform);
        var company = await maker.MakeCompanyAsync(more: timeZone is null ? null : new { timeZone });
        maker.UseCompany(company.Id());
        var branch = await maker.MakeBranchAsync(company.Id());
        var year = await maker.MakeYearAsync(company.Id(), calendarYear ?? Today.Year);
        if (open)
        {
            await maker.OpenEverythingAsync(company.Id(), year);
            year = await maker.GetYearAsync(company.Id(), year.Id());
        }

        var person = await AdminPerson.CreateAsync(platform);
        person.UseCompany(company.Id(), true, branch.Id());
        return new World(maker, person, company, branch, year);
    }

    private static JsonElement PeriodOf(JsonElement year, int month) => year.GetProperty("periods")[month - 1];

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

    private static long? PeriodIdOf(JsonElement context) => context.GetProperty("current").GetProperty("financialPeriod") is { ValueKind: JsonValueKind.Object } period ? period.Id() : null;

    private static long? YearIdOf(JsonElement context) => context.GetProperty("current").GetProperty("financialYear") is { ValueKind: JsonValueKind.Object } year ? year.Id() : null;

    private static string[] Missing(JsonElement context) => [.. context.GetProperty("missing").EnumerateArray().Select(word => word.GetString()!)];

    private async Task<List<LogEntry>> EntriesAsync(AdminPerson person)
    {
        await platform.FlushOutboxesAsync();
        return await AdminLog.OfTypesByAsync(["ChangeActiveCompany", "ChangeActiveBranch", "ChangeActiveFinancialPeriod"], person.UserId);
    }

    private static async Task<List<string[]>> RowsOfAsync(AdminPerson person) =>
        await AdminDb.RowsAsync(
            "SELECT working_company_id, last_branch_id, last_financial_period_id FROM administration.user_working_contexts WHERE user_id = @user AND is_deleted = false ORDER BY used_at",
            ("user", person.UserId));

    // --- what can be chosen --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_options_of_a_company_list_its_years_and_its_periods_with_the_year_each_belongs_to_and_the_dates_and_status_in_lower_case()
    {
        var world = await WorldAsync();
        var year = world.Year;

        using var response = await world.Person.GetAsync($"{Url}/options?companyId={world.Company.Id()}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var options = await response.ReadJsonAsync();
        options.PropertyNames().ShouldBe(["company", "branches", "years", "periods"], ignoreOrder: true);

        var years = options.GetProperty("years").EnumerateArray().ToList();
        years.Count.ShouldBe(1);
        years[0].PropertyNames().ShouldBe(["id", "code", "name"], ignoreOrder: true);
        years[0].Id().ShouldBe(year.Id());
        years[0].Text("code").ShouldBe(year.Text("code"));
        years[0].Text("name").ShouldBe(year.Text("name"));

        var periods = options.GetProperty("periods").EnumerateArray().ToList();
        periods.Count.ShouldBe(12);
        periods.ShouldAllBe(period => period.PropertyNames().SequenceEqual(PeriodFields));
        periods.Select(period => period.Id()).ShouldBe(year.PeriodIds(), "in the order of the calendar");
        periods.ShouldAllBe(period => period.GetProperty("yearId").GetInt64() == year.Id());
        periods.ShouldAllBe(period => period.Text("status") == "open");
        periods[11].Text("code").ShouldBe($"{year.Text("startDate")![..4]}-12");
        periods[11].Text("name").ShouldBe($"December {year.Text("startDate")![..4]}");
        periods[11].Text("startDate").ShouldBe($"{year.Text("startDate")![..4]}-12-01");
        periods[11].Text("endDate").ShouldBe($"{year.Text("startDate")![..4]}-12-31");
    }

    [Fact]
    public async Task A_closed_or_locked_period_is_offered_to_be_read_and_a_draft_a_deleted_or_a_switched_off_one_is_not()
    {
        var world = await WorldAsync(open: false);
        var maker = world.Maker;
        var ids = world.Year.PeriodIds();
        await maker.DoAsync(YearUrl(world.Year.Id()), "open", world.Company.Id());
        foreach (var id in ids.Take(4))
        {
            await maker.DoAsync(PeriodUrl(id), "open", world.Company.Id());
        }

        await maker.DoAsync(PeriodUrl(ids[1]), "close", world.Company.Id());
        await maker.DoAsync(PeriodUrl(ids[2]), "close", world.Company.Id());
        await maker.DoAsync(PeriodUrl(ids[2]), "lock", world.Company.Id());
        await maker.DoAsync(PeriodUrl(ids[4]), "deactivate", world.Company.Id());
        (await maker.DeleteAsync(PeriodUrl(ids[5]), world.Company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var response = await world.Person.GetAsync($"{Url}/options?companyId={world.Company.Id()}");

        var offered = (await response.ReadJsonAsync()).GetProperty("periods").EnumerateArray().Select(period => (period.Id(), period.Text("status"))).ToList();
        offered.ShouldBe([(ids[0], "open"), (ids[1], "closed"), (ids[2], "locked"), (ids[3], "open")], "the five that are drafts, switched off or deleted (the fifth, the sixth, and the rest) are not offered");
    }

    [Fact]
    public async Task A_year_that_is_a_draft_switched_off_or_deleted_is_not_offered_and_nor_are_the_periods_of_a_year_that_is_not()
    {
        var world = await WorldAsync();
        var maker = world.Maker;
        var draft = await maker.MakeYearAsync(world.Company.Id(), world.Year.Text("startDate") is { } start ? int.Parse(start[..4], CultureInfo.InvariantCulture) + 1 : 2030);
        var deleted = await maker.MakeYearAsync(world.Company.Id(), int.Parse(world.Year.Text("startDate")![..4], CultureInfo.InvariantCulture) + 2);
        (await maker.DeleteAsync(YearUrl(deleted.Id()), world.Company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The first year is closed and then switched off: it and its periods are no longer offered.
        var ids = world.Year.PeriodIds();
        foreach (var id in ids)
        {
            await maker.DoAsync(PeriodUrl(id), "close", world.Company.Id());
        }

        await maker.DoAsync(YearUrl(world.Year.Id()), "close", world.Company.Id());
        await maker.DoAsync(YearUrl(world.Year.Id()), "deactivate", world.Company.Id());

        using var response = await world.Person.GetAsync($"{Url}/options?companyId={world.Company.Id()}");

        var options = await response.ReadJsonAsync();
        options.GetProperty("years").GetArrayLength().ShouldBe(0, "a draft, a deleted one and a switched-off one are all out");
        options.GetProperty("periods").GetArrayLength().ShouldBe(0, "the periods of a year that is not offered cannot be reached from the header");
        _ = draft;
    }

    [Fact]
    public async Task The_options_of_a_company_never_show_another_companys_years_or_periods()
    {
        var world = await WorldAsync();
        var other = await world.Maker.MakeCompanyAsync();
        world.Maker.UseCompany(other.Id());
        var foreign = await world.Maker.MakeYearAsync(other.Id(), Today.Year);
        await world.Maker.OpenEverythingAsync(other.Id(), foreign);
        world.Person.UseCompany(other.Id());

        using var mine = await world.Person.GetAsync($"{Url}/options?companyId={world.Company.Id()}");
        using var theirs = await world.Person.GetAsync($"{Url}/options?companyId={other.Id()}");

        (await mine.ReadJsonAsync()).GetProperty("years").EnumerateArray().Select(year => year.Id()).ShouldBe([world.Year.Id()]);
        (await theirs.ReadJsonAsync()).GetProperty("years").EnumerateArray().Select(year => year.Id()).ShouldBe([foreign.Id()]);
    }

    // --- where a person starts -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task With_nothing_remembered_a_person_starts_in_the_open_period_that_holds_today_and_the_context_names_its_year_too()
    {
        var world = await WorldAsync();
        var today = Today;

        var context = await ContextAsync(world.Person);

        var period = context.GetProperty("current").GetProperty("financialPeriod");
        period.PropertyNames().ShouldBe(PeriodFields);
        period.Id().ShouldBe(PeriodOf(world.Year, today.Month).Id(), "this month's period");
        period.GetProperty("yearId").GetInt64().ShouldBe(world.Year.Id());
        period.Text("status").ShouldBe("open");
        var year = context.GetProperty("current").GetProperty("financialYear");
        year.PropertyNames().ShouldBe(["id", "code", "name"], ignoreOrder: true);
        year.Id().ShouldBe(world.Year.Id());
        year.Text("name").ShouldBe(world.Year.Text("name"));
        Missing(context).ShouldBeEmpty();
        (await RowsOfAsync(world.Person)).ShouldBeEmpty("restoring a start is not a choice: nothing is remembered and nothing is logged");
        (await EntriesAsync(world.Person)).ShouldBeEmpty();
    }

    [Fact]
    public async Task What_a_person_chose_in_the_company_wins_even_when_it_is_closed_and_it_survives_every_later_call()
    {
        var world = await WorldAsync();
        var maker = world.Maker;
        var march = PeriodOf(world.Year, 3).Id();
        await maker.DoAsync(PeriodUrl(march), "close", world.Company.Id());

        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = world.Branch.Id(), financialPeriodId = march });

        for (var call = 0; call < 3; call++)
        {
            var context = await ContextAsync(world.Person);
            PeriodIdOf(context).ShouldBe(march);
            context.GetProperty("current").GetProperty("financialPeriod").Text("status").ShouldBe("closed");
        }

        (await RowsOfAsync(world.Person)).ShouldHaveSingleItem()[2].ShouldBe(march.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_remembered_period_that_can_no_longer_be_chosen_is_skipped_for_the_open_period_that_holds_today()
    {
        var world = await WorldAsync();
        var maker = world.Maker;
        var march = PeriodOf(world.Year, 3).Id();
        await maker.DoAsync(PeriodUrl(march), "close", world.Company.Id());
        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), financialPeriodId = march });
        await maker.DoAsync(PeriodUrl(march), "deactivate", world.Company.Id());

        var context = await ContextAsync(world.Person);

        PeriodIdOf(context).ShouldBe(PeriodOf(world.Year, Today.Month).Id());
    }

    [Fact]
    public async Task When_no_open_period_holds_today_the_latest_open_period_is_chosen()
    {
        // A year long past, whose periods are all Open: today is in none of them, so the latest, December, is where a person starts.
        var world = await WorldAsync(calendarYear: 2020);

        var context = await ContextAsync(world.Person);

        PeriodIdOf(context).ShouldBe(PeriodOf(world.Year, 12).Id());
    }

    [Fact]
    public async Task When_no_period_is_open_the_latest_one_that_can_be_chosen_is_chosen()
    {
        var world = await WorldAsync(open: false, calendarYear: 2020);
        await world.Maker.CloseAllPeriodsAsync(world.Company.Id(), world.Year);
        await world.Maker.DoAsync(PeriodUrl(PeriodOf(world.Year, 12).Id()), "lock", world.Company.Id());

        var context = await ContextAsync(world.Person);

        PeriodIdOf(context).ShouldBe(PeriodOf(world.Year, 12).Id());
        context.GetProperty("current").GetProperty("financialPeriod").Text("status").ShouldBe("locked");
        Missing(context).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_company_with_no_period_to_choose_has_none_and_nothing_missing_because_there_is_nothing_to_choose()
    {
        var world = await WorldAsync(open: false);

        var context = await ContextAsync(world.Person);

        PeriodIdOf(context).ShouldBeNull("the periods are drafts");
        YearIdOf(context).ShouldBeNull();
        Missing(context).ShouldBeEmpty();
        context.GetProperty("current").GetProperty("branch").ValueKind.ShouldBe(JsonValueKind.Object);
    }

    [Fact]
    public async Task A_branch_still_to_choose_is_the_only_thing_missing_while_the_period_is_settled_by_its_own_rule()
    {
        var world = await WorldAsync();
        var second = await world.Maker.MakeBranchAsync(world.Company.Id());
        world.Person.AddBranch(world.Company.Id(), second.Id());

        var context = await ContextAsync(world.Person);

        context.GetProperty("current").GetProperty("branch").ValueKind.ShouldBe(JsonValueKind.Null);
        Missing(context).ShouldBe(["branch"], "a period is never missing when the company has any to choose");
        PeriodIdOf(context).ShouldBe(PeriodOf(world.Year, Today.Month).Id());
    }

    [Fact]
    public async Task Today_is_the_date_in_the_companys_time_zone_so_a_company_far_ahead_of_utc_and_one_far_behind_it_start_in_different_periods()
    {
        // Eleven one-day periods around today, so that the date in a time zone decides which one holds it.
        async Task<(AdminPerson Person, JsonElement Company, JsonElement Year)> DaysAsync(string zone)
        {
            var maker = await FinancialManagerAsync(platform);
            var company = await maker.MakeCompanyAsync(more: new { timeZone = zone });
            maker.UseCompany(company.Id());
            var branch = await maker.MakeBranchAsync(company.Id());
            var first = DateOnly.FromDateTime(Today).AddDays(-5);
            var yearForm = YearForm(2026, pattern: "none");
            yearForm["startDate"] = first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            yearForm["endDate"] = first.AddDays(10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            using var made = await maker.PostAsync(Years, yearForm, company.Id());
            made.StatusCode.ShouldBe(HttpStatusCode.Created, await made.Content.ReadAsStringAsync(Ct));
            var year = await made.ReadJsonAsync();
            for (var day = 0; day <= 10; day++)
            {
                var date = first.AddDays(day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                await maker.MakePeriodAsync(company.Id(), year.Id(), day + 1, date, date);
            }

            year = await maker.GetYearAsync(company.Id(), year.Id());
            await maker.OpenEverythingAsync(company.Id(), year);
            var person = await AdminPerson.CreateAsync(platform);
            person.UseCompany(company.Id(), true, branch.Id());
            return (person, company, year);
        }

        var ahead = await DaysAsync("Pacific/Kiritimati");
        var behind = await DaysAsync("Etc/GMT+12");

        var aheadContext = await ContextAsync(ahead.Person);
        var behindContext = await ContextAsync(behind.Person);

        var utcNow = TimeProvider.System.GetUtcNow();
        var expectedAhead = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, TimeZoneInfo.FindSystemTimeZoneById("Pacific/Kiritimati")).DateTime);
        var expectedBehind = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, TimeZoneInfo.FindSystemTimeZoneById("Etc/GMT+12")).DateTime);
        expectedAhead.ShouldNotBe(expectedBehind, "the two zones are never on the same date");

        aheadContext.GetProperty("current").GetProperty("financialPeriod").Text("startDate").ShouldBe(expectedAhead.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        behindContext.GetProperty("current").GetProperty("financialPeriod").Text("startDate").ShouldBe(expectedBehind.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_company_with_no_time_zone_is_on_utc()
    {
        var world = await WorldAsync();
        var maker = world.Maker;
        world.Company.IsNull("timeZone").ShouldBeTrue();

        var context = await ContextAsync(world.Person);

        PeriodIdOf(context).ShouldBe(PeriodOf(world.Year, Today.Month).Id());
        _ = maker;
    }

    // --- choosing --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_choice_with_a_period_is_answered_with_the_context_that_results_and_is_remembered_for_the_person_and_company()
    {
        var world = await WorldAsync();
        var june = PeriodOf(world.Year, 6);

        var context = await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = world.Branch.Id(), financialPeriodId = june.Id() });

        PeriodIdOf(context).ShouldBe(june.Id());
        YearIdOf(context).ShouldBe(world.Year.Id());
        context.GetProperty("current").GetProperty("financialPeriod").Text("name").ShouldBe(june.Text("name"));
        Missing(context).ShouldBeEmpty();

        var row = (await RowsOfAsync(world.Person)).ShouldHaveSingleItem();
        row.ShouldBe([world.Company.Id().ToString(CultureInfo.InvariantCulture), world.Branch.Id().ToString(CultureInfo.InvariantCulture), june.Id().ToString(CultureInfo.InvariantCulture)]);
    }

    [Fact]
    public async Task A_closed_or_locked_period_may_be_chosen_to_read_it()
    {
        var world = await WorldAsync();
        var january = PeriodOf(world.Year, 1).Id();
        var february = PeriodOf(world.Year, 2).Id();
        await world.Maker.DoAsync(PeriodUrl(january), "close", world.Company.Id());
        await world.Maker.DoAsync(PeriodUrl(february), "close", world.Company.Id());
        await world.Maker.DoAsync(PeriodUrl(february), "lock", world.Company.Id());

        PeriodIdOf(await ChooseAsync(world.Person, new { companyId = world.Company.Id(), financialPeriodId = january })).ShouldBe(january);
        var locked = await ChooseAsync(world.Person, new { companyId = world.Company.Id(), financialPeriodId = february });

        PeriodIdOf(locked).ShouldBe(february);
        locked.GetProperty("current").GetProperty("financialPeriod").Text("status").ShouldBe("locked");
    }

    [Fact]
    public async Task A_period_that_the_company_cannot_offer_is_a_422_whatever_the_reason_and_nothing_is_remembered_or_logged()
    {
        var world = await WorldAsync(open: false);
        var maker = world.Maker;
        var ids = world.Year.PeriodIds();
        await maker.DoAsync(YearUrl(world.Year.Id()), "open", world.Company.Id());
        await maker.DoAsync(PeriodUrl(ids[0]), "open", world.Company.Id());
        await maker.DoAsync(PeriodUrl(ids[1]), "open", world.Company.Id());
        await maker.DoAsync(PeriodUrl(ids[1]), "close", world.Company.Id());
        await maker.DoAsync(PeriodUrl(ids[1]), "deactivate", world.Company.Id());
        (await maker.DeleteAsync(PeriodUrl(ids[2]), world.Company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var other = await maker.MakeCompanyAsync();
        maker.UseCompany(other.Id());
        var foreignYear = await maker.MakeYearAsync(other.Id(), Today.Year);
        await maker.OpenEverythingAsync(other.Id(), foreignYear);

        var refused = new Dictionary<string, long>
        {
            ["a draft"] = ids[3],
            ["switched off"] = ids[1],
            ["deleted"] = ids[2],
            ["another company's"] = foreignYear.PeriodIds()[0],
            ["not there"] = 987_654_321,
        };

        foreach (var (why, period) in refused)
        {
            using var response = await world.Person.PutAsync(Url, new { companyId = world.Company.Id(), branchId = world.Branch.Id(), financialPeriodId = period });

            var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "context.period_unavailable");
            problem.Text("detail").ShouldBe("The selected financial period is not available for this company. Select another period.", why);
        }

        (await RowsOfAsync(world.Person)).ShouldBeEmpty();
        (await EntriesAsync(world.Person)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_period_of_a_year_that_is_switched_off_cannot_be_chosen_either()
    {
        var world = await WorldAsync();
        var ids = world.Year.PeriodIds();
        foreach (var id in ids)
        {
            await world.Maker.DoAsync(PeriodUrl(id), "close", world.Company.Id());
        }

        await world.Maker.DoAsync(YearUrl(world.Year.Id()), "close", world.Company.Id());
        await world.Maker.DoAsync(YearUrl(world.Year.Id()), "deactivate", world.Company.Id());

        using var response = await world.Person.PutAsync(Url, new { companyId = world.Company.Id(), financialPeriodId = ids[0] });

        await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "context.period_unavailable");
    }

    [Fact]
    public async Task A_period_left_out_is_settled_by_the_same_rule_as_at_sign_in_and_switching_back_to_a_company_restores_the_period_used_there()
    {
        var world = await WorldAsync();
        var other = await world.Maker.MakeCompanyAsync();
        world.Maker.UseCompany(other.Id());
        var otherBranch = await world.Maker.MakeBranchAsync(other.Id());
        var otherYear = await world.Maker.MakeYearAsync(other.Id(), Today.Year);
        await world.Maker.OpenEverythingAsync(other.Id(), otherYear);
        world.Person.UseCompany(other.Id(), true, otherBranch.Id());
        var april = PeriodOf(world.Year, 4).Id();
        var october = PeriodOf(otherYear, 10).Id();

        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), financialPeriodId = april });
        var settled = await ChooseAsync(world.Person, new { companyId = other.Id() });
        PeriodIdOf(settled).ShouldBe(PeriodOf(otherYear, Today.Month).Id(), "nothing used there yet, so the open period that holds today");

        await ChooseAsync(world.Person, new { companyId = other.Id(), financialPeriodId = october });
        var back = await ChooseAsync(world.Person, new { companyId = world.Company.Id() });
        PeriodIdOf(back).ShouldBe(april, "the period they used in this company, not the one they used last anywhere");
        PeriodIdOf(await ChooseAsync(world.Person, new { companyId = other.Id() })).ShouldBe(october);
    }

    [Fact]
    public async Task What_is_remembered_cannot_name_a_period_of_another_company_the_database_refuses_it()
    {
        var world = await WorldAsync();
        var other = await world.Maker.MakeCompanyAsync();
        world.Maker.UseCompany(other.Id());
        var foreignYear = await world.Maker.MakeYearAsync(other.Id(), Today.Year);
        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = world.Branch.Id(), financialPeriodId = PeriodOf(world.Year, 5).Id() });

        var refusal = await Should.ThrowAsync<Npgsql.PostgresException>(() => AdminDb.ExecuteAsync(
            "UPDATE administration.user_working_contexts SET last_financial_period_id = @period WHERE user_id = @user",
            ("period", foreignYear.PeriodIds()[0]),
            ("user", world.Person.UserId)));

        refusal.SqlState.ShouldBe("23503");
    }

    [Fact]
    public async Task A_period_cannot_be_deleted_while_somebody_remembers_it_and_a_draft_that_was_remembered_is_not_a_start()
    {
        var world = await WorldAsync();
        var january = PeriodOf(world.Year, 1).Id();
        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), financialPeriodId = january });

        // An opened period cannot be deleted at all, so the key that protects what is remembered is never the one that refuses it.
        using var refused = await world.Maker.DeleteAsync(PeriodUrl(january), world.Company.Id());
        await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.not_draft");

        PeriodIdOf(await ContextAsync(world.Person)).ShouldBe(january);
    }

    // --- what is written to the activity log ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_change_of_only_the_period_is_one_entry_named_for_the_period_about_the_new_period_with_the_whole_old_and_new_context_by_id_and_by_name()
    {
        var world = await WorldAsync();
        var june = PeriodOf(world.Year, 6);
        var july = PeriodOf(world.Year, 7);
        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = world.Branch.Id(), financialPeriodId = june.Id() });
        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = world.Branch.Id(), financialPeriodId = july.Id() });

        var entries = await EntriesAsync(world.Person);

        entries.Select(entry => entry.Type).ShouldBe(["ChangeActiveCompany", "ChangeActiveFinancialPeriod"]);
        var change = entries[1];
        change.FinancialPeriodId.ShouldBe(july.Id(), "the entry is about the period they moved to");
        change.CompanyId.ShouldBe(world.Company.Id());
        change.BranchId.ShouldBe(world.Branch.Id());
        change.Old!.Value.GetProperty("financialPeriodId").GetInt64().ShouldBe(june.Id());
        change.New!.Value.GetProperty("financialPeriodId").GetInt64().ShouldBe(july.Id());
        change.New!.Value.GetProperty("companyId").GetInt64().ShouldBe(world.Company.Id());
        change.Description.ShouldBe(
            $"Changed the working context from '{world.Company.Text("name")}' / '{world.Branch.Text("name")}' / '{june.Text("name")}' to '{world.Company.Text("name")}' / '{world.Branch.Text("name")}' / '{july.Text("name")}'");

        var old = change.Metadata!.Value.GetProperty("old");
        old.Text("company").ShouldBe(world.Company.Text("name"));
        old.Text("branch").ShouldBe(world.Branch.Text("name"));
        old.Text("financialPeriod").ShouldBe(june.Text("name"));
        old.Text("financialYear").ShouldBe(world.Year.Text("name"));
        var now = change.Metadata!.Value.GetProperty("new");
        now.Text("financialPeriod").ShouldBe(july.Text("name"));
        now.Text("financialYear").ShouldBe(world.Year.Text("name"));

        entries[0].FinancialPeriodId.ShouldBe(june.Id(), "the first choice carries the period it chose");
    }

    [Fact]
    public async Task A_change_of_the_branch_is_named_for_the_branch_and_a_change_of_the_company_for_the_company_whatever_else_changed_with_it()
    {
        var world = await WorldAsync();
        var second = await world.Maker.MakeBranchAsync(world.Company.Id());
        world.Person.AddBranch(world.Company.Id(), second.Id());
        var other = await world.Maker.MakeCompanyAsync();
        world.Maker.UseCompany(other.Id());
        var otherBranch = await world.Maker.MakeBranchAsync(other.Id());
        var otherYear = await world.Maker.MakeYearAsync(other.Id(), Today.Year);
        await world.Maker.OpenEverythingAsync(other.Id(), otherYear);
        world.Person.UseCompany(other.Id(), true, otherBranch.Id());

        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = world.Branch.Id(), financialPeriodId = PeriodOf(world.Year, 1).Id() });
        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = second.Id(), financialPeriodId = PeriodOf(world.Year, 2).Id() });
        await ChooseAsync(world.Person, new { companyId = other.Id(), branchId = otherBranch.Id(), financialPeriodId = PeriodOf(otherYear, 3).Id() });

        var entries = await EntriesAsync(world.Person);

        entries.Select(entry => entry.Type).ShouldBe(["ChangeActiveCompany", "ChangeActiveBranch", "ChangeActiveCompany"], "the branch changed and so did the period: the outermost is named");
        entries[1].FinancialPeriodId.ShouldBe(PeriodOf(world.Year, 2).Id());
        entries[2].FinancialPeriodId.ShouldBe(PeriodOf(otherYear, 3).Id());
        entries[2].CompanyId.ShouldBe(other.Id());
    }

    [Fact]
    public async Task Choosing_what_they_already_have_writes_nothing_and_logs_nothing_even_with_a_period()
    {
        var world = await WorldAsync();
        var june = PeriodOf(world.Year, 6).Id();

        for (var call = 0; call < 3; call++)
        {
            await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = world.Branch.Id(), financialPeriodId = june });
        }

        (await RowsOfAsync(world.Person)).Count.ShouldBe(1);
        (await EntriesAsync(world.Person)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_remembered_period_that_is_gone_makes_the_next_choice_a_change_of_the_period_that_the_rule_settled_on()
    {
        var world = await WorldAsync();
        var march = PeriodOf(world.Year, 3).Id();
        await world.Maker.DoAsync(PeriodUrl(march), "close", world.Company.Id());
        await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = world.Branch.Id(), financialPeriodId = march });
        await world.Maker.DoAsync(PeriodUrl(march), "deactivate", world.Company.Id());

        var settled = await ChooseAsync(world.Person, new { companyId = world.Company.Id(), branchId = world.Branch.Id() });

        PeriodIdOf(settled).ShouldBe(PeriodOf(world.Year, Today.Month).Id());
        var entries = await EntriesAsync(world.Person);
        entries.Select(entry => entry.Type).ShouldBe(["ChangeActiveCompany", "ChangeActiveFinancialPeriod"]);
        entries[1].Old!.Value.GetProperty("financialPeriodId").GetInt64().ShouldBe(march);
        (await RowsOfAsync(world.Person)).ShouldHaveSingleItem()[2].ShouldBe(PeriodOf(world.Year, Today.Month).Id().ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task The_checks_are_made_in_the_order_company_branch_period_and_a_period_with_a_missing_company_is_a_company_that_is_not_theirs()
    {
        var world = await WorldAsync();
        var stranger = await AdminPerson.CreateAsync(platform);

        using var notTheirs = await stranger.PutAsync(Url, new { companyId = world.Company.Id(), financialPeriodId = PeriodOf(world.Year, 1).Id() });
        using var wrongBranch = await world.Person.PutAsync(Url, new { companyId = world.Company.Id(), branchId = 987_654_321, financialPeriodId = 987_654_322 });

        await notTheirs.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        await wrongBranch.ProblemAsync(HttpStatusCode.Forbidden, "context.branch_not_authorized");
    }
}
