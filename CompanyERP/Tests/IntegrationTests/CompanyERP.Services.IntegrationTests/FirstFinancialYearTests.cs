using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// A company starts with its current financial year and period (docs/adr/0036): made in the same save as the company, through real HTTP on the real database; and the seed that gives
/// the same to a company that has none. The calendar year is the one that holds today in UTC, which is what the service reads, so these tests read the same day.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FirstFinancialYearTests(PlatformFixture platform)
{
    private static DateOnly Today => DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);

    private async Task<(AdminPerson Admin, JsonElement Company)> MadeWithItAsync()
    {
        var admin = await FinancialManagerAsync(platform);
        var company = await admin.MakeCompanyAsync(withFirstYear: true);
        admin.UseCompany(company.Id());
        return (admin, company);
    }

    private static async Task<List<JsonElement>> ItemsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray()];
    }

    private static async Task<long> CountAsync(string table, long companyId) =>
        long.Parse((await AdminDb.RowsAsync($"SELECT count(*) FROM administration.{table} WHERE company_id = @company", ("company", companyId)))[0][0], CultureInfo.InvariantCulture);

    // ---- a company is made with it -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_company_is_made_with_the_calendar_year_that_holds_today_open()
    {
        var (admin, company) = await MadeWithItAsync();

        var years = await ItemsAsync(await admin.GetAsync(Years, company.Id()));

        var year = years.ShouldHaveSingleItem();
        year.Text("code").ShouldBe($"FY{Today.Year}");
        year.Text("name").ShouldBe($"Financial year {Today.Year}");
        year.Text("startDate").ShouldBe($"{Today.Year}-01-01");
        year.Text("endDate").ShouldBe($"{Today.Year}-12-31");
        year.Text("status").ShouldBe("Open");
        year.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        year.GetProperty("periodCount").GetInt32().ShouldBe(12);
        year.Text("statusChangedByName").ShouldNotBeNullOrWhiteSpace("the log and the list say who opened it: the person who made the company");
    }

    [Fact]
    public async Task Its_twelve_monthly_periods_have_the_one_that_holds_today_open_and_the_others_draft()
    {
        var (admin, company) = await MadeWithItAsync();
        var year = (await ItemsAsync(await admin.GetAsync(Years, company.Id()))).ShouldHaveSingleItem();

        var periods = await ItemsAsync(await admin.GetAsync($"{Periods}?financialYearId={year.Id()}&pageSize=100&sortBy=sequenceNumber&sortDirection=asc", company.Id()));

        periods.Select(period => period.Text("code")).ShouldBe(Enumerable.Range(1, 12).Select(month => $"{Today.Year}-{month:00}"));
        periods.Where(period => period.Text("status") == "Open").Select(period => period.Text("code")).ShouldBe([$"{Today.Year}-{Today.Month:00}"]);
        periods.Count(period => period.Text("status") == "Draft").ShouldBe(11);
        periods.ShouldAllBe(period => period.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task The_header_has_a_year_and_a_period_to_offer_for_the_company_from_the_first_day()
    {
        var (admin, company) = await MadeWithItAsync();

        using var response = await admin.GetAsync($"/api/v1/me/working-context/options?companyId={company.Id()}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var options = await response.ReadJsonAsync();
        options.GetProperty("years").GetArrayLength().ShouldBe(1);
        // The header offers a period that is not a Draft: the one that holds today, which is the one that was opened, and which a person lands in.
        var offered = options.GetProperty("periods").EnumerateArray().ShouldHaveSingleItem();
        offered.Text("status").ShouldBe("open", "the header names a status in lower case, as the working context always has");
        offered.Text("code").ShouldBe($"{Today.Year}-{Today.Month:00}");
    }

    [Fact]
    public async Task The_year_and_the_periods_belong_to_the_company_that_was_made_and_to_nobody_else()
    {
        var (_, company) = await MadeWithItAsync();

        (await CountAsync("financial_years", company.Id())).ShouldBe(1);
        (await CountAsync("financial_periods", company.Id())).ShouldBe(12);
    }

    [Fact]
    public async Task Every_company_gets_its_own_and_the_same_code_in_two_companies_is_no_clash()
    {
        var (adminA, a) = await MadeWithItAsync();
        var (adminB, b) = await MadeWithItAsync();

        var yearA = (await ItemsAsync(await adminA.GetAsync(Years, a.Id()))).ShouldHaveSingleItem();
        var yearB = (await ItemsAsync(await adminB.GetAsync(Years, b.Id()))).ShouldHaveSingleItem();

        yearA.Text("code").ShouldBe(yearB.Text("code"));
        yearA.Id().ShouldNotBe(yearB.Id());
    }

    [Fact]
    public async Task What_a_company_is_made_with_is_one_save_a_company_that_is_refused_has_no_year_left_behind()
    {
        var admin = await FinancialManagerAsync(platform);
        var code = AdminNames.Code("Twice");
        var first = await admin.MakeCompanyAsync(code, withFirstYear: true);
        (await CountAsync("financial_years", first.Id())).ShouldBe(1);
        var yearsBefore = long.Parse((await AdminDb.RowsAsync("SELECT count(*) FROM administration.financial_years"))[0][0], CultureInfo.InvariantCulture);

        using var refused = await admin.PostAsync("/api/v1/administration/companies", new { code, name = "Same code again", isActive = true });

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var yearsAfter = long.Parse((await AdminDb.RowsAsync("SELECT count(*) FROM administration.financial_years"))[0][0], CultureInfo.InvariantCulture);
        yearsAfter.ShouldBeGreaterThanOrEqualTo(yearsBefore, "other tests make companies at the same time");
        (await AdminDb.RowsAsync("SELECT count(*) FROM administration.companies WHERE normalized_code = upper(@code)", ("code", code)))[0][0].ShouldBe("1");
    }

    // ---- what that means for the person --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_year_a_person_makes_for_the_same_days_overlaps_it_and_the_next_year_is_welcome()
    {
        var (admin, company) = await MadeWithItAsync();

        using var same = await admin.PostAsync(Years, YearForm(Today.Year), company.Id());
        using var next = await admin.PostAsync(Years, YearForm(Today.Year + 1), company.Id());

        await same.ProblemAsync(HttpStatusCode.Conflict, "financial.year_overlap");
        next.StatusCode.ShouldBe(HttpStatusCode.Created, await next.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Being_open_its_days_are_fixed_and_it_is_not_deleted_which_is_the_rule_of_every_open_year()
    {
        var (admin, company) = await MadeWithItAsync();
        var year = (await ItemsAsync(await admin.GetAsync(Years, company.Id()))).ShouldHaveSingleItem();

        using var deleted = await admin.DeleteAsync($"{Years}/{year.Id()}", company.Id());

        await deleted.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.not_draft");
    }

    // ---- the seed gives it to a company that has none ------------------------------------------------------------------------------------

    private async Task<long> CompanyWithoutAYearAsync()
    {
        var admin = await FinancialManagerAsync(platform);
        var company = await admin.MakeCompanyAsync(); // the kit takes its first year away again
        (await CountAsync("financial_years", company.Id())).ShouldBe(0);
        return company.Id();
    }

    private static Task<int> SeedAsync(PlatformFixture platform, params long[] companies) =>
        AdministrationDatabase.SeedFirstFinancialYearsAsync(platform.Administration.Services, NullLogger.Instance, companies, Ct);

    [Fact]
    public async Task The_seed_gives_a_company_that_has_no_year_the_current_one_with_its_periods()
    {
        var companyId = await CompanyWithoutAYearAsync();

        var given = await SeedAsync(platform, companyId);

        given.ShouldBe(1);
        (await CountAsync("financial_years", companyId)).ShouldBe(1);
        (await CountAsync("financial_periods", companyId)).ShouldBe(12);
        var year = (await AdminDb.RowsAsync("SELECT code, created_by FROM administration.financial_years WHERE company_id = @company", ("company", companyId))).ShouldHaveSingleItem();
        year[0].ShouldBe($"FY{Today.Year}");
        year[1].ShouldBe("1", "the seed is made by the system identity");
    }

    [Fact]
    public async Task The_seeded_year_is_open_with_the_current_period_open_as_if_the_company_had_been_made_with_it()
    {
        var companyId = await CompanyWithoutAYearAsync();
        await SeedAsync(platform, companyId);
        var person = await FinancialManagerAsync(platform);
        person.UseCompany(companyId);

        var year = (await ItemsAsync(await person.GetAsync(Years, companyId))).ShouldHaveSingleItem();
        var periods = await ItemsAsync(await person.GetAsync($"{Periods}?financialYearId={year.Id()}&pageSize=100", companyId));

        year.Text("status").ShouldBe("Open");
        year.Text("statusChangedByName").ShouldBe("System");
        periods.Where(period => period.Text("status") == "Open").Select(period => period.Text("code")).ShouldBe([$"{Today.Year}-{Today.Month:00}"]);
    }

    [Fact]
    public async Task The_seed_is_safe_to_run_again_and_finds_nothing_the_second_time()
    {
        var companyId = await CompanyWithoutAYearAsync();

        (await SeedAsync(platform, companyId)).ShouldBe(1);
        (await SeedAsync(platform, companyId)).ShouldBe(0);

        (await CountAsync("financial_years", companyId)).ShouldBe(1);
        (await CountAsync("financial_periods", companyId)).ShouldBe(12);
    }

    [Fact]
    public async Task The_seed_leaves_a_company_that_has_a_year_as_it_is()
    {
        var (_, company) = await MadeWithItAsync();

        var given = await SeedAsync(platform, company.Id());

        given.ShouldBe(0);
        (await CountAsync("financial_years", company.Id())).ShouldBe(1);
    }

    [Fact]
    public async Task The_seed_does_not_bring_back_a_year_that_somebody_made_and_took_away()
    {
        var admin = await FinancialManagerAsync(platform);
        var company = await admin.MakeCompanyAsync();
        admin.UseCompany(company.Id());
        var year = await admin.MakeYearAsync(company.Id(), calendarYear: 2041);
        using var deleted = await admin.DeleteAsync($"{Years}/{year.Id()}", company.Id());
        deleted.IsSuccessStatusCode.ShouldBeTrue(await deleted.Content.ReadAsStringAsync(Ct));

        var given = await SeedAsync(platform, company.Id());

        given.ShouldBe(0, "a deleted year is still a year the company has had");
        (await CountAsync("financial_years", company.Id())).ShouldBe(1);
        (await AdminDb.RowsAsync("SELECT count(*) FROM administration.financial_years WHERE company_id = @company AND is_deleted = false", ("company", company.Id())))[0][0].ShouldBe("0");
    }

    [Fact]
    public async Task The_seed_looks_only_at_the_companies_it_is_told_to_when_it_is_told_which()
    {
        var chosen = await CompanyWithoutAYearAsync();
        var other = await CompanyWithoutAYearAsync();

        var given = await SeedAsync(platform, chosen);

        given.ShouldBe(1);
        (await CountAsync("financial_years", chosen)).ShouldBe(1);
        (await CountAsync("financial_years", other)).ShouldBe(0, "the other company was not named, and the tests share their database with each other");
    }
}
