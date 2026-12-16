using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>/api/v1/administration/financial-years</c> through real HTTP, with real tokens, on the real database: who may ask, where the person works, making a year with the
/// periods its pattern makes, reading it, and listing years. A year belongs to the company the person is working in, which arrives in <c>X-Company-Id</c> and is checked
/// against their scope before anything else; these tests use two companies wherever the point is that nothing of one can be seen or reached from the other.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FinancialYearsTests(PlatformFixture platform)
{
    private static readonly string[] SummaryFields =
        ["id", "code", "name", "startDate", "endDate", "status", "isActive", "isDeleted", "periodCount", "statusChangedAt", "statusChangedByName", "version"];

    private static readonly string[] DetailFields = [.. SummaryFields, "periods", "createdAt", "modifiedAt"];

    private static readonly string[] PeriodFields =
        ["id", "financialYearId", "yearCode", "sequenceNumber", "code", "name", "startDate", "endDate", "status", "isActive", "isDeleted", "statusChangedAt", "statusChangedByName", "version"];

    private static async Task<long> CountLiveAsync(long companyId, string code) =>
        long.Parse(
            (await AdminDb.RowsAsync(
                "SELECT count(*) FROM administration.financial_years WHERE company_id = @company AND normalized_code = upper(@code) AND is_deleted = false",
                ("company", companyId),
                ("code", code)))[0][0],
            CultureInfo.InvariantCulture);

    // --- who may ask -----------------------------------------------------------------------------------------------------------------

    public static TheoryData<string, string, string> Endpoints => new()
    {
        { "GET", "", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.View },
        { "GET", "/{id}", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.View },
        { "POST", "", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Create },
        { "PUT", "/{id}", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Edit },
        { "POST", "/{id}/activate", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Edit },
        { "POST", "/{id}/deactivate", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Edit },
        { "DELETE", "/{id}", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Delete },
        { "POST", "/{id}/restore", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Restore },
        { "POST", "/{id}/open", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Open },
        { "POST", "/{id}/close", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Close },
        { "POST", "/{id}/lock", PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Lock },
    };

    /// <summary>The endpoints that every one of the eleven above is among, plus the reopening, which has no permission of its own at the gate (see the life-cycle tests).</summary>
    public static TheoryData<string, string> AllEndpoints => new()
    {
        { "GET", "" }, { "GET", "/{id}" }, { "POST", "" }, { "PUT", "/{id}" }, { "POST", "/{id}/activate" }, { "POST", "/{id}/deactivate" }, { "DELETE", "/{id}" },
        { "POST", "/{id}/restore" }, { "POST", "/{id}/open" }, { "POST", "/{id}/close" }, { "POST", "/{id}/lock" }, { "POST", "/{id}/reopen" },
    };

    [Theory]
    [MemberData(nameof(AllEndpoints))]
    public async Task Without_signing_in_every_endpoint_is_a_401_the_application_can_recognise(string method, string path)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), Years + path.Replace("{id}", "1", StringComparison.Ordinal));

        using var response = await client.SendAsync(request, Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Without_the_permission_each_endpoint_is_a_403_with_the_code_the_application_switches_on(string method, string path, string permission)
    {
        var (admin, company) = await WorkingAsync(platform);
        var year = await admin.MakeYearAsync(company.Id());

        var person = await AdminPerson.CreateAsync(platform, [.. YearPermissions.Where(code => code != permission)]);
        person.UseCompany(company.Id());

        using var response = await person.SendAsync(
            new HttpMethod(method),
            Years + path.Replace("{id}", year.Id().ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal),
            method is "POST" or "PUT" ? "{}" : null,
            company: company.Id());

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    [Fact]
    public async Task The_permissions_of_the_periods_give_nothing_here_and_the_permissions_of_the_years_give_nothing_there()
    {
        var (admin, company) = await WorkingAsync(platform);
        _ = admin;
        var periodsOnly = await AdminPerson.CreateAsync(platform, PeriodPermissions);
        periodsOnly.UseCompany(company.Id());
        var yearsOnly = await AdminPerson.CreateAsync(platform, YearPermissions);
        yearsOnly.UseCompany(company.Id());

        using var years = await periodsOnly.GetAsync(Years, company.Id());
        using var periods = await yearsOnly.GetAsync(Periods, company.Id());

        await years.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        await periods.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    [Fact]
    public async Task The_company_and_branch_permissions_give_nothing_here()
    {
        var (_, company) = await WorkingAsync(platform);
        var person = await AdminPerson.CreateAsync(platform, [.. AdminPerson.CompanyManager, .. AdminPerson.BranchManager]);
        person.UseCompany(company.Id());

        using var response = await person.GetAsync(Years, company.Id());

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    // --- where the person works ---------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(AllEndpoints))]
    public async Task Every_endpoint_needs_the_company_the_person_is_working_in_and_a_missing_one_is_a_400_never_a_default(string method, string path)
    {
        var (admin, company) = await WorkingAsync(platform);
        var year = await admin.MakeYearAsync(company.Id());

        using var response = await admin.SendAsync(
            new HttpMethod(method),
            Years + path.Replace("{id}", year.Id().ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal),
            method is "POST" or "PUT" ? "{}" : null);

        await response.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
    }

    [Fact]
    public async Task A_company_the_person_may_not_use_is_a_403_and_looks_the_same_whether_or_not_it_exists()
    {
        var (admin, company) = await WorkingAsync(platform);
        var other = await admin.MakeCompanyAsync();
        var stranger = await FinancialManagerAsync(platform);
        stranger.UseCompany(company.Id());

        using var existing = await stranger.GetAsync(Years, company: other.Id());
        using var missing = await stranger.GetAsync(Years, company: 987_654_321);

        var first = await existing.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        var second = await missing.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
        first.Text("title").ShouldBe(second.Text("title"));
    }

    [Fact]
    public async Task A_year_of_another_company_is_a_404_on_every_endpoint_even_to_someone_who_may_work_in_both()
    {
        var (admin, company) = await WorkingAsync(platform);
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var foreign = await admin.MakeYearAsync(other.Id());

        foreach (var (method, path) in new[]
        {
            ("GET", ""), ("PUT", ""), ("POST", "/activate"), ("POST", "/deactivate"), ("DELETE", ""), ("POST", "/restore"), ("POST", "/open"), ("POST", "/close"), ("POST", "/lock"), ("POST", "/reopen"),
        })
        {
            using var response = await admin.SendAsync(
                new HttpMethod(method),
                YearUrl(foreign.Id()) + path,
                method is "POST" or "PUT" ? new { code = "X", name = "X", startDate = "2026-01-01", endDate = "2026-12-31", version = 1, reason = "A reason" } : null,
                company: company.Id());

            await response.ProblemAsync(HttpStatusCode.NotFound, "financial_year.not_found");
        }

        (await admin.GetYearAsync(other.Id(), foreign.Id())).Text("status").ShouldBe("Draft", "the other company's year is untouched");
    }

    [Fact]
    public async Task A_year_that_does_not_exist_is_a_404_with_its_own_code()
    {
        var (admin, company) = await WorkingAsync(platform);

        using var response = await admin.GetAsync(YearUrl(999_999_999), company.Id());

        await response.ProblemAsync(HttpStatusCode.NotFound, "financial_year.not_found");
    }

    // --- making a year -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_year_is_made_in_the_company_the_person_is_working_in_with_twelve_monthly_periods_and_found_at_the_address_the_answer_gives()
    {
        var (admin, company) = await WorkingAsync(platform);
        var code = AdminNames.Code("FY2026");

        using var response = await admin.PostAsync(Years, new { code, name = "Calendar 2026", startDate = "2026-01-01", endDate = "2026-12-31" }, company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var year = await response.ReadJsonAsync();
        year.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        year.Id().ShouldBeGreaterThan(999);
        year.Text("code").ShouldBe(code);
        year.Text("name").ShouldBe("Calendar 2026");
        year.Text("startDate").ShouldBe("2026-01-01");
        year.Text("endDate").ShouldBe("2026-12-31");
        year.Text("status").ShouldBe("Draft");
        year.Flag("isActive").ShouldBeTrue("a form that does not say, means a year that is switched on");
        year.Flag("isDeleted").ShouldBeFalse();
        year.GetProperty("periodCount").GetInt32().ShouldBe(12, "monthly unless the form says otherwise");
        year.IsNull("statusChangedAt").ShouldBeTrue();
        year.IsNull("statusChangedByName").ShouldBeTrue();
        year.Version().ShouldBeGreaterThan(0u);
        year.IsNull("modifiedAt").ShouldBeTrue();
        DateTimeOffset.Parse(year.Text("createdAt")!, CultureInfo.InvariantCulture).ShouldBe(TimeProvider.System.GetUtcNow(), TimeSpan.FromMinutes(2));

        var periods = year.GetProperty("periods").EnumerateArray().ToList();
        periods.Count.ShouldBe(12);
        periods.ShouldAllBe(period => period.PropertyNames().SequenceEqual(PeriodFields));
        periods.ShouldAllBe(period => period.Text("status") == "Draft" && period.Flag("isActive") && !period.Flag("isDeleted"));
        periods.ShouldAllBe(period => period.GetProperty("financialYearId").GetInt64() == year.Id() && period.Text("yearCode") == code);
        periods.Select(period => period.GetProperty("sequenceNumber").GetInt32()).ShouldBe(Enumerable.Range(1, 12));
        periods.Select(period => period.Text("code")).ShouldBe(Enumerable.Range(1, 12).Select(month => $"2026-{month:00}"));
        periods[0].Text("name").ShouldBe("January 2026");
        periods[0].Text("startDate").ShouldBe("2026-01-01");
        periods[0].Text("endDate").ShouldBe("2026-01-31");
        periods[1].Text("endDate").ShouldBe("2026-02-28");
        periods[11].Text("name").ShouldBe("December 2026");
        periods[11].Text("endDate").ShouldBe("2026-12-31");

        response.Headers.Location!.ToString().ShouldEndWith(YearUrl(year.Id()));
        using var found = await admin.GetAsync(response.Headers.Location.ToString(), company.Id());
        found.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await found.ReadJsonAsync()).ShouldBeTheSameRecordAs(year);
    }

    [Fact]
    public async Task The_pattern_decides_the_periods_quarterly_makes_four_and_none_makes_none_and_a_pattern_is_not_case_sensitive()
    {
        var (admin, company) = await WorkingAsync(platform);

        var quarterly = await admin.MakeYearAsync(company.Id(), 2027, "Quarterly");
        quarterly.GetProperty("periods").EnumerateArray().Select(period => period.Text("name")).ShouldBe(["Quarter 1 2027", "Quarter 2 2027", "Quarter 3 2027", "Quarter 4 2027"]);
        quarterly.GetProperty("periods").EnumerateArray().Select(period => period.Text("code")).ShouldBe(["2027-Q1", "2027-Q2", "2027-Q3", "2027-Q4"]);
        quarterly.GetProperty("periods")[3].Text("endDate").ShouldBe("2027-12-31");

        var none = await admin.MakeYearAsync(company.Id(), 2028, "NONE");
        none.GetProperty("periods").GetArrayLength().ShouldBe(0);
        none.GetProperty("periodCount").GetInt32().ShouldBe(0);

        var left_out = await admin.MakeYearAsync(company.Id(), 2029, pattern: null);
        left_out.GetProperty("periods").GetArrayLength().ShouldBe(12);
    }

    [Fact]
    public async Task A_year_that_does_not_follow_the_calendar_gets_periods_that_start_where_it_does_and_the_last_ends_where_it_ends()
    {
        var (admin, company) = await WorkingAsync(platform);

        using var response = await admin.PostAsync(
            Years,
            new { code = AdminNames.Code("FY"), name = "Fiscal", startDate = "2026-04-15", endDate = "2027-04-14" },
            company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var periods = (await response.ReadJsonAsync()).GetProperty("periods").EnumerateArray().ToList();
        periods.Count.ShouldBe(12);
        periods[0].Text("startDate").ShouldBe("2026-04-15");
        periods[0].Text("endDate").ShouldBe("2026-05-14");
        periods[11].Text("startDate").ShouldBe("2027-03-15");
        periods[11].Text("endDate").ShouldBe("2027-04-14");
    }

    [Fact]
    public async Task Nothing_a_request_says_can_name_the_company_of_a_new_year()
    {
        var (admin, company) = await WorkingAsync(platform);
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());

        using var response = await admin.PostAsync(
            Years,
            $$"""{"code":"{{AdminNames.Code("F")}}","name":"Forged","startDate":"2026-01-01","endDate":"2026-12-31","periodPattern":"none","companyId":{{other.Id()}},"company_id":{{other.Id()}},"id":5}""",
            company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var year = await response.ReadJsonAsync();
        year.Id().ShouldNotBe(5);
        (await AdminDb.RowsAsync("SELECT company_id FROM administration.financial_years WHERE id = @id", ("id", year.Id())))[0][0].ShouldBe(company.Id().ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task What_is_typed_is_tidied_and_a_year_may_be_made_switched_off()
    {
        var (admin, company) = await WorkingAsync(platform);
        var code = AdminNames.Code("Mix");

        using var response = await admin.PostAsync(Years, new { code = $" {code} ", name = "  Spaced  ", startDate = "2026-01-01", endDate = "2026-12-31", isActive = false, periodPattern = "none" }, company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var year = await response.ReadJsonAsync();
        year.Text("code").ShouldBe(code);
        year.Text("name").ShouldBe("Spaced");
        year.Flag("isActive").ShouldBeFalse();
    }

    [Fact]
    public async Task A_code_that_a_live_year_of_the_company_has_is_refused_in_any_case_and_names_the_field_and_nothing_is_made()
    {
        var (admin, company) = await WorkingAsync(platform);
        var code = AdminNames.Code("Dup");
        await admin.MakeYearAsync(company.Id(), 2026, "none", code);

        foreach (var attempt in new[] { code, code.ToUpperInvariant(), code.ToLowerInvariant(), $"  {code} " })
        {
            using var response = await admin.PostAsync(Years, YearForm(2027, attempt, pattern: "none"), company.Id());

            var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "financial.code_taken");
            problem.FieldErrors("code").ShouldBe(["Another financial year of this company already has this code. Choose a different one."]);
        }

        (await CountLiveAsync(company.Id(), code)).ShouldBe(1);
    }

    [Fact]
    public async Task The_same_code_is_fine_in_another_company_and_again_once_the_year_that_had_it_is_deleted()
    {
        var (admin, company) = await WorkingAsync(platform);
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var code = AdminNames.Code("Same");
        var first = await admin.MakeYearAsync(company.Id(), 2026, "none", code);

        using var inOther = await admin.PostAsync(Years, YearForm(2026, code, pattern: "none"), other.Id());
        inOther.StatusCode.ShouldBe(HttpStatusCode.Created, "codes are unique within a company, not across them");

        (await admin.DeleteAsync(YearUrl(first.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var again = await admin.PostAsync(Years, YearForm(2026, code, pattern: "none"), company.Id());
        again.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("2026-06-30", "2027-06-29")]
    [InlineData("2025-06-01", "2026-01-01")]
    [InlineData("2026-12-31", "2027-12-30")]
    [InlineData("2026-03-01", "2026-03-31")]
    [InlineData("2025-01-01", "2027-12-31")]
    public async Task Days_that_overlap_another_year_of_the_company_are_refused_on_the_date_fields_and_the_year_that_has_them_is_named(string start, string end)
    {
        var (admin, company) = await WorkingAsync(platform);
        var existing = await admin.MakeYearAsync(company.Id(), 2026, "none");

        using var response = await admin.PostAsync(
            Years,
            new { code = AdminNames.Code("Clash"), name = "Clash", startDate = start, endDate = end, periodPattern = "none" },
            company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "financial.year_overlap");
        problem.FieldsOf().ShouldBe(["endDate", "startDate"]);
        problem.FieldErrors("startDate").ShouldHaveSingleItem().ShouldContain(existing.Text("name")!);
        problem.FieldErrors("startDate").ShouldHaveSingleItem().ShouldContain("1 January 2026 to 31 December 2026");
    }

    [Fact]
    public async Task Years_that_touch_without_a_shared_day_are_fine_so_are_years_with_a_gap_between_them_and_the_same_days_in_another_company()
    {
        var (admin, company) = await WorkingAsync(platform);
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        await admin.MakeYearAsync(company.Id(), 2026, "none");

        (await admin.PostAsync(Years, YearForm(2027, pattern: "none"), company.Id())).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await admin.PostAsync(Years, YearForm(2030, pattern: "none"), company.Id())).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await admin.PostAsync(Years, YearForm(2026, pattern: "none"), other.Id())).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    public static TheoryData<string, object?, string> BrokenFields => new()
    {
        { "code", "", "Enter the financial year code." },
        { "code", "has space", "The code can use letters, digits, hyphens and underscores only." },
        { "code", new string('A', 31), "The code can have at most 30 characters." },
        { "name", "", "Enter the financial year name." },
        { "name", new string('N', 201), "The name can have at most 200 characters." },
        { "startDate", null, "Enter the start date." },
        { "endDate", null, "Enter the end date." },
        { "endDate", "2026-01-01", "The end date must be after the start date." },
        { "endDate", "2025-12-31", "The end date must be after the start date." },
        { "periodPattern", "weekly", "The period pattern is monthly, quarterly or none." },
    };

    [Theory]
    [MemberData(nameof(BrokenFields))]
    public async Task Each_rule_is_reported_against_the_field_it_is_about_and_nothing_is_made(string field, object? value, string message)
    {
        var (admin, company) = await WorkingAsync(platform);
        var code = AdminNames.Code("Bad");
        var form = YearForm(2026, code);
        form[field] = value;

        using var response = await admin.PostAsync(Years, form, company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldsOf().ShouldBe([field]);
        problem.FieldErrors(field).ShouldBe([message]);
        (await CountLiveAsync(company.Id(), field == "code" ? (string)value! : code)).ShouldBe(0);
    }

    [Fact]
    public async Task A_year_that_would_make_more_than_a_hundred_and_twenty_periods_is_refused_on_the_pattern_and_the_other_patterns_make_it()
    {
        var (admin, company) = await WorkingAsync(platform);
        var form = YearForm(2026, pattern: "monthly");
        form["endDate"] = "2040-12-31";

        using var refused = await admin.PostAsync(Years, form, company.Id());
        (await refused.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("periodPattern")
            .ShouldBe(["That would make more than 120 periods. Choose quarterly or none, or shorter dates."]);

        form["periodPattern"] = "quarterly";
        using var quarterly = await admin.PostAsync(Years, form, company.Id());
        quarterly.StatusCode.ShouldBe(HttpStatusCode.Created, await quarterly.Content.ReadAsStringAsync(Ct));
        (await quarterly.ReadJsonAsync()).GetProperty("periodCount").GetInt32().ShouldBe(60);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("""{"code":"A","name":"A","startDate":"not a date","endDate":"2026-12-31"}""")]
    public async Task A_body_that_is_not_a_form_is_a_400_problem(string body)
    {
        var (admin, company) = await WorkingAsync(platform);

        using var response = await admin.PostAsync(Years, body, company.Id());

        await response.ProblemAsync(HttpStatusCode.BadRequest);
    }

    // --- one year --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_year_is_read_in_full_with_its_periods_in_order_and_only_while_working_in_its_own_company()
    {
        var (admin, company) = await WorkingAsync(platform);
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");

        using var here = await admin.GetAsync(YearUrl(made.Id()), company.Id());
        using var there = await admin.GetAsync(YearUrl(made.Id()), other.Id());

        here.StatusCode.ShouldBe(HttpStatusCode.OK);
        var year = await here.ReadJsonAsync();
        year.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        year.GetProperty("periods").EnumerateArray().Select(period => period.GetProperty("sequenceNumber").GetInt32()).ShouldBe([1, 2, 3, 4]);
        year.GetProperty("periodCount").GetInt32().ShouldBe(4);

        await there.ProblemAsync(HttpStatusCode.NotFound, "financial_year.not_found");
    }

    [Fact]
    public async Task A_deleted_year_is_not_found_by_its_id_and_neither_are_its_periods()
    {
        var (admin, company) = await WorkingAsync(platform);
        var made = await admin.MakeYearAsync(company.Id());
        var periodId = made.PeriodIds()[0];

        (await admin.DeleteAsync(YearUrl(made.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await (await admin.GetAsync(YearUrl(made.Id()), company.Id())).ProblemAsync(HttpStatusCode.NotFound, "financial_year.not_found");
        await (await admin.GetAsync(PeriodUrl(periodId), company.Id())).ProblemAsync(HttpStatusCode.NotFound, "financial_period.not_found");
    }

    // --- the list ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_is_a_page_of_summaries_of_this_companys_years_with_the_number_of_periods_each_has()
    {
        var (admin, company) = await WorkingAsync(platform);
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var monthly = await admin.MakeYearAsync(company.Id(), 2026);
        var none = await admin.MakeYearAsync(company.Id(), 2027, "none");
        await admin.MakeYearAsync(other.Id(), 2026);

        using var response = await admin.GetAsync(Years, company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.ReadJsonAsync();
        page.PropertyNames().ShouldBe(["items", "page", "pageSize", "totalCount", "totalPages", "hasPrevious", "hasNext"], ignoreOrder: true);
        page.GetProperty("totalCount").GetInt64().ShouldBe(2, "the other company's year is not here");
        var items = page.GetProperty("items").EnumerateArray().ToList();
        items.ShouldAllBe(item => item.PropertyNames().SequenceEqual(SummaryFields));
        items.Select(item => item.Id()).ShouldBe([monthly.Id(), none.Id()], "the first day of the year, earliest first, by default");
        items.Select(item => item.GetProperty("periodCount").GetInt32()).ShouldBe([12, 0]);
    }

    [Fact]
    public async Task The_list_is_sorted_by_one_of_the_columns_it_offers_either_way_and_by_the_first_day_when_asked_for_anything_else()
    {
        var (admin, company) = await WorkingAsync(platform);
        var a = await admin.MakeYearAsync(company.Id(), 2026, "monthly", AdminNames.Code("B"));
        var b = await admin.MakeYearAsync(company.Id(), 2027, "none", AdminNames.Code("C"));
        var c = await admin.MakeYearAsync(company.Id(), 2028, "quarterly", AdminNames.Code("A"));
        await admin.DoAsync(YearUrl(c.Id()), "open", company.Id());

        async Task<long[]> OrderAsync(string query)
        {
            using var response = await admin.GetAsync($"{Years}?{query}", company.Id());
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Id())];
        }

        (await OrderAsync("sortBy=code")).ShouldBe([c.Id(), a.Id(), b.Id()]);
        (await OrderAsync("sortBy=code&sortDirection=desc")).ShouldBe([b.Id(), a.Id(), c.Id()]);
        (await OrderAsync("sortBy=startDate&sortDirection=desc")).ShouldBe([c.Id(), b.Id(), a.Id()]);
        (await OrderAsync("sortBy=endDate")).ShouldBe([a.Id(), b.Id(), c.Id()]);
        (await OrderAsync("sortBy=periodCount&sortDirection=desc")).ShouldBe([a.Id(), c.Id(), b.Id()]);
        (await OrderAsync("sortBy=status")).ShouldBe([a.Id(), b.Id(), c.Id()], "Draft before Open, as the life cycle goes");
        (await OrderAsync("sortBy=status&sortDirection=desc"))[0].ShouldBe(c.Id());
        (await OrderAsync("sortBy=name")).Length.ShouldBe(3);
        (await OrderAsync("sortBy=isActive")).Length.ShouldBe(3);
        (await OrderAsync("sortBy=createdAt&sortDirection=desc")).ShouldBe([c.Id(), b.Id(), a.Id()]);
        (await OrderAsync("sortBy=nothing-of-the-kind")).ShouldBe([a.Id(), b.Id(), c.Id()]);
        (await OrderAsync("sortBy=%3Bdrop%20table%20x")).ShouldBe([a.Id(), b.Id(), c.Id()]);
    }

    [Fact]
    public async Task The_deleted_years_can_be_read_with_the_one_deleted_last_first()
    {
        var (admin, company) = await WorkingAsync(platform);
        var a = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var b = await admin.MakeYearAsync(company.Id(), 2027, "none");
        var c = await admin.MakeYearAsync(company.Id(), 2028, "none");
        foreach (var year in new[] { b, c, a })
        {
            (await admin.DeleteAsync(YearUrl(year.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        async Task<long[]> OrderAsync(string direction)
        {
            using var response = await admin.GetAsync($"{Years}?status=deleted&sortBy=deletedAt&sortDirection={direction}", company.Id());
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Id())];
        }

        (await OrderAsync("desc")).ShouldBe([a.Id(), c.Id(), b.Id()]);
        (await OrderAsync("asc")).ShouldBe([b.Id(), c.Id(), a.Id()]);
    }

    [Fact]
    public async Task The_list_is_paged_and_a_page_or_size_out_of_range_is_brought_into_range()
    {
        var (admin, company) = await WorkingAsync(platform);
        for (var year = 2020; year < 2025; year++)
        {
            await admin.MakeYearAsync(company.Id(), year, "none");
        }

        using var second = await admin.GetAsync($"{Years}?page=2&pageSize=2", company.Id());
        using var wild = await admin.GetAsync($"{Years}?page=-4&pageSize=100000", company.Id());

        var page = await second.ReadJsonAsync();
        page.GetProperty("items").GetArrayLength().ShouldBe(2);
        page.GetProperty("page").GetInt32().ShouldBe(2);
        page.GetProperty("totalCount").GetInt64().ShouldBe(5);
        page.GetProperty("totalPages").GetInt32().ShouldBe(3);
        page.GetProperty("hasPrevious").GetBoolean().ShouldBeTrue();
        page.GetProperty("hasNext").GetBoolean().ShouldBeTrue();

        var clamped = await wild.ReadJsonAsync();
        clamped.GetProperty("page").GetInt32().ShouldBe(1);
        clamped.GetProperty("pageSize").GetInt32().ShouldBe(200);
    }

    [Fact]
    public async Task The_list_can_be_searched_by_code_and_name_and_what_is_typed_is_only_ever_text()
    {
        var (admin, company) = await WorkingAsync(platform);
        var marker = Guid.NewGuid().ToString("N")[..8];
        var named = await admin.MakeYearAsync(company.Id(), 2026, "none", $"ZQ{marker}");
        using var rename = await admin.PutAsync(YearUrl(named.Id()), new { code = named.Text("code"), name = $"Fiscal 100% {marker}_x", startDate = "2026-01-01", endDate = "2026-12-31", isActive = true, version = named.Version() }, company.Id());
        rename.StatusCode.ShouldBe(HttpStatusCode.OK);
        await admin.MakeYearAsync(company.Id(), 2027, "none");

        async Task<int> CountAsync(string search)
        {
            using var response = await admin.GetAsync($"{Years}?search={Uri.EscapeDataString(search)}", company.Id());
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            return (await response.ReadJsonAsync()).GetProperty("items").GetArrayLength();
        }

        (await CountAsync($"zq{marker}")).ShouldBe(1, "by code, whatever the case");
        (await CountAsync($"100% {marker}")).ShouldBe(1, "by name, and a percent sign is a percent sign");
        (await CountAsync($"{marker}_x")).ShouldBe(1, "an underscore is an underscore");
        (await CountAsync("%")).ShouldBe(1, "a lone percent matches only what has one");
        (await CountAsync("no such year anywhere")).ShouldBe(0);
        (await CountAsync("   ")).ShouldBe(2, "blank is no search");
    }

    [Fact]
    public async Task The_list_is_narrowed_by_state_and_by_where_the_year_is_in_its_life_cycle()
    {
        var (admin, company) = await WorkingAsync(platform);
        var draft = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var open = await admin.MakeYearAsync(company.Id(), 2027, "monthly");
        await admin.DoAsync(YearUrl(open.Id()), "open", company.Id());
        var off = await admin.MakeYearAsync(company.Id(), 2028, "none", active: false);
        var gone = await admin.MakeYearAsync(company.Id(), 2029, "none");
        (await admin.DeleteAsync(YearUrl(gone.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        async Task<long[]> IdsAsync(string query)
        {
            using var response = await admin.GetAsync($"{Years}?{query}", company.Id());
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Id())];
        }

        (await IdsAsync("")).ShouldBe([draft.Id(), open.Id(), off.Id()], "everything that is not deleted");
        (await IdsAsync("status=all")).ShouldBe([draft.Id(), open.Id(), off.Id()]);
        (await IdsAsync("status=active")).ShouldBe([draft.Id(), open.Id()]);
        (await IdsAsync("status=INACTIVE")).ShouldBe([off.Id()]);
        (await IdsAsync("status=deleted")).ShouldBe([gone.Id()]);
        (await IdsAsync("lifecycle=Open")).ShouldBe([open.Id()]);
        (await IdsAsync("lifecycle=draft")).ShouldBe([draft.Id(), off.Id()]);
        (await IdsAsync("lifecycle=Closed")).ShouldBeEmpty();
        (await IdsAsync("lifecycle=all")).ShouldBe([draft.Id(), open.Id(), off.Id()]);
        (await IdsAsync("lifecycle=draft&status=inactive")).ShouldBe([off.Id()]);
    }

    [Theory]
    [InlineData("status=sideways", "status", "The status is all, active, inactive or deleted.")]
    [InlineData("lifecycle=archived", "lifecycle", "The lifecycle is Draft, Open, Closed or Locked.")]
    public async Task A_status_or_lifecycle_that_is_not_one_is_a_400_on_that_field(string query, string field, string message)
    {
        var (admin, company) = await WorkingAsync(platform);

        using var response = await admin.GetAsync($"{Years}?{query}", company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors(field).ShouldBe([message]);
    }

    [Fact]
    public async Task A_year_shows_the_person_who_last_changed_its_status_by_the_name_they_had_then_and_when()
    {
        var (admin, company) = await WorkingAsync(platform);
        var year = await admin.MakeYearAsync(company.Id());

        var before = TimeProvider.System.GetUtcNow();
        var opened = await admin.DoAsync(YearUrl(year.Id()), "open", company.Id());

        opened.Text("statusChangedByName").ShouldBe($"Test {admin.Username}");
        DateTimeOffset.Parse(opened.Text("statusChangedAt")!, CultureInfo.InvariantCulture).ShouldBeInRange(before.AddSeconds(-2), TimeProvider.System.GetUtcNow().AddSeconds(2));

        using var list = await admin.GetAsync(Years, company.Id());
        var row = (await list.ReadJsonAsync()).GetProperty("items").EnumerateArray().Single(item => item.Id() == year.Id());
        row.Text("statusChangedByName").ShouldBe($"Test {admin.Username}");
        row.Text("status").ShouldBe("Open");
    }
}
