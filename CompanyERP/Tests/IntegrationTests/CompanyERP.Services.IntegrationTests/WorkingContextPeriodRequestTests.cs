using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The financial period a request names, checked on every request by the service that holds the periods (<c>X-Financial-Period-Id</c>): it must be a period of the company, switched
/// on, not a draft and not deleted (a Closed or Locked one is fine, to read), or the answer is 422 <c>context.period_unavailable</c>, whatever the endpoint is. The valid one becomes
/// the period of the request. Real periods made through the API, real tokens, the real middleware.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class WorkingContextPeriodRequestTests(PlatformFixture platform)
{
    private const string Probe = "/api/v1/test-probe";

    private const string Branches = "/api/v1/administration/branches";

    private sealed record World(AdminPerson Person, JsonElement Company, JsonElement Branch, JsonElement Year, long Draft, long Open, long Closed, long Locked, long Inactive, long Deleted);

    /// <summary>A company with a year of four quarters and a person who may do everything in it: the periods are a Draft, Open, Closed, Locked, one switched off and one deleted.</summary>
    private async Task<World> WorldAsync()
    {
        var (admin, company) = await FinancialKit.WorkingAsync(platform);
        var branch = await admin.MakeBranchAsync(company.Id());
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var months = new[] { ("2026-01-01", "2026-01-31"), ("2026-02-01", "2026-02-28"), ("2026-03-01", "2026-03-31"), ("2026-04-01", "2026-04-30"), ("2026-05-01", "2026-05-31"), ("2026-06-01", "2026-06-30") };
        var ids = new List<long>();
        foreach (var (index, (start, end)) in months.Index())
        {
            ids.Add((await admin.MakePeriodAsync(company.Id(), year.Id(), index + 1, start, end)).Id());
        }

        // The periods cover only January to June, so the year cannot be opened: make the rest of it one more period.
        ids.Add((await admin.MakePeriodAsync(company.Id(), year.Id(), 7, "2026-07-01", "2026-12-31")).Id());
        await admin.DoAsync(YearUrl(year.Id()), "open", company.Id());

        // ids[0] Open, ids[1] Closed, ids[2] Locked, ids[3] Open then switched off after closing, ids[4] Draft, ids[5] deleted, ids[6] spare.
        await admin.DoAsync(PeriodUrl(ids[0]), "open", company.Id());
        await admin.DoAsync(PeriodUrl(ids[1]), "open", company.Id());
        await admin.DoAsync(PeriodUrl(ids[1]), "close", company.Id());
        await admin.DoAsync(PeriodUrl(ids[2]), "open", company.Id());
        await admin.DoAsync(PeriodUrl(ids[2]), "close", company.Id());
        await admin.DoAsync(PeriodUrl(ids[2]), "lock", company.Id());
        await admin.DoAsync(PeriodUrl(ids[3]), "open", company.Id());
        await admin.DoAsync(PeriodUrl(ids[3]), "close", company.Id());
        await admin.DoAsync(PeriodUrl(ids[3]), "deactivate", company.Id());
        (await admin.DeleteAsync(PeriodUrl(ids[5]), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        return new World(admin, company, branch, year, Draft: ids[4], Open: ids[0], Closed: ids[1], Locked: ids[2], Inactive: ids[3], Deleted: ids[5]);
    }

    private static Dictionary<string, string> Period(long id) => new() { ["X-Financial-Period-Id"] = id.ToString(CultureInfo.InvariantCulture) };

    private static Task<HttpResponseMessage> AskAsync(AdminPerson person, string path, long? company, long? period, long? branch = null) =>
        person.SendAsync(HttpMethod.Get, path, company: company, branch: branch, headers: period is { } id ? Period(id) : null);

    // --- the check on every request ----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Open")]
    [InlineData("Closed")]
    [InlineData("Locked")]
    public async Task A_period_of_the_company_that_is_switched_on_and_not_a_draft_is_accepted_on_any_endpoint_and_a_closed_or_locked_one_may_be_read(string which)
    {
        var world = await WorldAsync();
        var period = which switch { "Open" => world.Open, "Closed" => world.Closed, _ => world.Locked };

        using var response = await AskAsync(world.Person, Branches, world.Company.Id(), period);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Inactive")]
    [InlineData("Deleted")]
    [InlineData("AnotherCompanys")]
    [InlineData("Nonexistent")]
    public async Task A_period_that_cannot_be_worked_in_is_a_422_on_every_endpoint_whatever_it_is_for_and_the_words_are_the_ones_the_context_uses(string which)
    {
        var world = await WorldAsync();
        var other = await world.Person.MakeCompanyAsync();
        world.Person.UseCompany(other.Id());
        var foreignYear = await world.Person.MakeYearAsync(other.Id(), 2026, "quarterly");
        await world.Person.OpenEverythingAsync(other.Id(), foreignYear);
        var period = which switch
        {
            "Draft" => world.Draft,
            "Inactive" => world.Inactive,
            "Deleted" => world.Deleted,
            "AnotherCompanys" => foreignYear.PeriodIds()[0],
            _ => 987_654_321,
        };

        foreach (var path in new[] { Branches, $"{Probe}/period", "/api/v1/administration/financial-years", "/api/v1/administration/companies" })
        {
            using var response = await AskAsync(world.Person, path, world.Company.Id(), period);

            var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "context.period_unavailable");
            problem.Text("detail").ShouldBe("The selected financial period is not available for this company. Select another period.", path);
        }
    }

    [Fact]
    public async Task A_period_that_stops_being_available_is_refused_on_the_very_next_request()
    {
        var world = await WorldAsync();
        using (var before = await AskAsync(world.Person, Branches, world.Company.Id(), world.Closed))
        {
            before.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await world.Person.DoAsync(PeriodUrl(world.Closed), "deactivate", world.Company.Id());

        using var after = await AskAsync(world.Person, Branches, world.Company.Id(), world.Closed);

        await after.ProblemAsync(HttpStatusCode.UnprocessableEntity, "context.period_unavailable");
    }

    [Fact]
    public async Task A_period_with_no_company_is_a_missing_company_and_a_company_the_person_may_not_use_is_refused_before_the_period_is_looked_at()
    {
        var world = await WorldAsync();
        var stranger = await AdminPerson.CreateAsync(platform, [.. YearPermissions]);

        using var noCompany = await AskAsync(world.Person, Branches, company: null, world.Open);
        using var notTheirs = await AskAsync(stranger, Years, world.Company.Id(), world.Open);
        using var notTheirsAndNoPeriod = await AskAsync(stranger, Years, world.Company.Id(), 987_654_321);

        await noCompany.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
        await notTheirs.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        await notTheirsAndNoPeriod.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("1.5")]
    [InlineData("99999999999999999999")]
    public async Task A_period_header_that_is_not_one_positive_whole_number_is_a_400_malformed(string value)
    {
        var world = await WorldAsync();

        using var response = await world.Person.SendAsync(HttpMethod.Get, Branches, company: world.Company.Id(), headers: new Dictionary<string, string> { ["X-Financial-Period-Id"] = value });

        await response.ProblemAsync(HttpStatusCode.BadRequest, "context.malformed");
    }

    [Fact]
    public async Task The_endpoints_that_repair_the_context_ignore_the_period_header_so_a_tab_that_remembers_a_bad_one_can_always_ask_again()
    {
        var world = await WorldAsync();

        foreach (var period in new[] { world.Draft, world.Deleted, 987_654_321L })
        {
            using var response = await world.Person.SendAsync(HttpMethod.Get, "/api/v1/me/working-context", headers: Period(period));

            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    // --- an endpoint that needs a period -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_valid_period_becomes_the_period_of_the_request_with_the_company_and_no_branch_unless_one_was_sent()
    {
        var world = await WorldAsync();

        using var response = await AskAsync(world.Person, $"{Probe}/period", world.Company.Id(), world.Open);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var seen = await response.ReadJsonAsync();
        seen.GetProperty("companyId").GetInt64().ShouldBe(world.Company.Id());
        seen.GetProperty("periodId").GetInt64().ShouldBe(world.Open);
        seen.IsNull("branchId").ShouldBeTrue("a period needs a company and not a branch");

        using var withBranch = await AskAsync(world.Person, $"{Probe}/period", world.Company.Id(), world.Closed, world.Branch.Id());
        (await withBranch.ReadJsonAsync()).GetProperty("branchId").GetInt64().ShouldBe(world.Branch.Id(), "a branch that was sent is checked and kept");
    }

    [Fact]
    public async Task An_endpoint_that_needs_a_period_refuses_a_request_without_one_with_a_400_and_without_a_company_says_the_company_first()
    {
        var world = await WorldAsync();

        using var noPeriod = await AskAsync(world.Person, $"{Probe}/period", world.Company.Id(), period: null);
        using var nothing = await AskAsync(world.Person, $"{Probe}/period", company: null, period: null);

        await noPeriod.ProblemAsync(HttpStatusCode.BadRequest, "context.period_required");
        await nothing.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
    }

    [Fact]
    public async Task An_endpoint_that_needs_a_branch_and_a_period_asks_for_the_branch_first_and_then_the_period()
    {
        var world = await WorldAsync();

        using var noBranch = await AskAsync(world.Person, $"{Probe}/branch-and-period", world.Company.Id(), world.Open);
        using var noPeriod = await AskAsync(world.Person, $"{Probe}/branch-and-period", world.Company.Id(), period: null, branch: world.Branch.Id());
        using var both = await AskAsync(world.Person, $"{Probe}/branch-and-period", world.Company.Id(), world.Open, world.Branch.Id());

        await noBranch.ProblemAsync(HttpStatusCode.BadRequest, "context.branch_required");
        await noPeriod.ProblemAsync(HttpStatusCode.BadRequest, "context.period_required");
        both.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_period_that_is_a_draft_is_refused_by_the_endpoint_that_needs_one_as_well()
    {
        var world = await WorldAsync();

        using var response = await AskAsync(world.Person, $"{Probe}/period", world.Company.Id(), world.Draft);

        await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "context.period_unavailable");
    }

    [Fact]
    public async Task The_gateway_routes_the_years_and_periods_to_Administration_which_says_the_company_is_needed()
    {
        var visitor = await Visitor.SignInAsync(platform, mustChangePassword: false, "system-administrator");

        using var years = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, "/api/v1/administration/financial-years");
        using var periods = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, "/api/v1/administration/financial-periods");

        // Only Administration can say this, so it is Administration that answered both.
        await years.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
        await periods.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
    }

    [Fact]
    public async Task The_gateway_passes_the_company_and_the_period_on_untouched_so_the_period_is_checked_the_same_way_through_it()
    {
        var world = await WorldAsync();
        using var client = platform.Gateway.CreateClient();

        async Task<HttpResponseMessage> AskThroughAsync(string path, long period)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", world.Person.Token);
            request.Headers.Add("X-Company-Id", world.Company.Id().ToString(CultureInfo.InvariantCulture));
            request.Headers.Add("X-Financial-Period-Id", period.ToString(CultureInfo.InvariantCulture));
            return await client.SendAsync(request, Ct);
        }

        foreach (var path in new[] { "/api/v1/administration/financial-years", "/api/v1/administration/financial-periods" })
        {
            using var accepted = await AskThroughAsync(path, world.Locked);
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync(Ct));
            (await accepted.ReadJsonAsync()).GetProperty("totalCount").GetInt64().ShouldBeGreaterThan(0, "the company reached Administration, so its years and periods are listed");

            using var refused = await AskThroughAsync(path, world.Draft);
            await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "context.period_unavailable");
        }
    }
}
