using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>/api/v1/administration/financial-periods</c> through real HTTP, with real tokens, on the real database: who may ask, where the person works, making a period inside a year
/// of the company, changing it as far as its status allows, switching it on and off, deleting and restoring it, and listing periods. A period belongs to a year of the company
/// the person is working in; nothing of another company can be seen or reached.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FinancialPeriodsTests(PlatformFixture platform)
{
    private static readonly string[] SummaryFields =
        ["id", "financialYearId", "yearCode", "sequenceNumber", "code", "name", "startDate", "endDate", "status", "isActive", "isDeleted", "statusChangedAt", "statusChangedByName", "version"];

    private static readonly string[] DetailFields = [.. SummaryFields, "createdAt", "modifiedAt"];

    private async Task<(AdminPerson Admin, JsonElement Company)> WorkingAsync() => await FinancialKit.WorkingAsync(platform);

    private static Dictionary<string, object?> Form(JsonElement period, string? name = null, string? start = null, string? end = null, string? code = null, int? number = null, bool? active = null, uint? version = null) => new()
    {
        ["sequenceNumber"] = number ?? period.GetProperty("sequenceNumber").GetInt32(),
        ["code"] = code ?? period.Text("code"),
        ["name"] = name ?? period.Text("name"),
        ["startDate"] = start ?? period.Text("startDate"),
        ["endDate"] = end ?? period.Text("endDate"),
        ["isActive"] = active ?? period.Flag("isActive"),
        ["version"] = version ?? period.Version(),
    };

    /// <summary>An empty year of 2026 (no periods made for it) and a period of it, a Draft, made by hand: June.</summary>
    private async Task<(AdminPerson Admin, JsonElement Company, JsonElement Year, JsonElement June)> WithJuneAsync()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var june = await admin.MakePeriodAsync(company.Id(), year.Id(), 6, "2026-06-01", "2026-06-30", AdminNames.Code("JUN"), "June 2026");
        return (admin, company, year, june);
    }

    // --- who may ask -----------------------------------------------------------------------------------------------------------------

    public static TheoryData<string, string, string> Endpoints => new()
    {
        { "GET", "", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.View },
        { "GET", "/{id}", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.View },
        { "POST", "", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Create },
        { "PUT", "/{id}", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Edit },
        { "POST", "/{id}/activate", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Edit },
        { "POST", "/{id}/deactivate", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Edit },
        { "DELETE", "/{id}", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Delete },
        { "POST", "/{id}/restore", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Restore },
        { "POST", "/{id}/open", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Open },
        { "POST", "/{id}/close", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Close },
        { "POST", "/{id}/lock", PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Lock },
    };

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
        using var request = new HttpRequestMessage(new HttpMethod(method), Periods + path.Replace("{id}", "1", StringComparison.Ordinal));

        using var response = await client.SendAsync(request, Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Without_the_permission_each_endpoint_is_a_403_with_the_code_the_application_switches_on(string method, string path, string permission)
    {
        var (admin, company, year, june) = await WithJuneAsync();
        _ = (admin, year);

        var person = await AdminPerson.CreateAsync(platform, [.. PeriodPermissions.Where(code => code != permission)]);
        person.UseCompany(company.Id());

        using var response = await person.SendAsync(
            new HttpMethod(method),
            Periods + path.Replace("{id}", june.Id().ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal),
            method is "POST" or "PUT" ? "{}" : null,
            company: company.Id());

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    [Theory]
    [MemberData(nameof(AllEndpoints))]
    public async Task Every_endpoint_needs_the_company_the_person_is_working_in_and_a_missing_one_is_a_400_never_a_default(string method, string path)
    {
        var (admin, _, _, june) = await WithJuneAsync();

        using var response = await admin.SendAsync(
            new HttpMethod(method),
            Periods + path.Replace("{id}", june.Id().ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal),
            method is "POST" or "PUT" ? "{}" : null);

        await response.ProblemAsync(HttpStatusCode.BadRequest, "context.company_required");
    }

    [Fact]
    public async Task A_period_of_another_company_is_a_404_on_every_endpoint_even_to_someone_who_may_work_in_both()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var foreignYear = await admin.MakeYearAsync(other.Id(), 2026, "none");
        var foreign = await admin.MakePeriodAsync(other.Id(), foreignYear.Id(), 1, "2026-01-01", "2026-01-31");

        foreach (var (method, path) in new[]
        {
            ("GET", ""), ("PUT", ""), ("POST", "/activate"), ("POST", "/deactivate"), ("DELETE", ""), ("POST", "/restore"), ("POST", "/open"), ("POST", "/close"), ("POST", "/lock"), ("POST", "/reopen"),
        })
        {
            using var response = await admin.SendAsync(
                new HttpMethod(method),
                PeriodUrl(foreign.Id()) + path,
                method is "POST" or "PUT" ? new { sequenceNumber = 1, code = "X", name = "X", startDate = "2026-01-01", endDate = "2026-01-31", version = 1, reason = "A reason" } : null,
                company: company.Id());

            await response.ProblemAsync(HttpStatusCode.NotFound, "financial_period.not_found");
        }

        (await admin.GetPeriodAsync(other.Id(), foreign.Id())).Text("status").ShouldBe("Draft");
    }

    [Fact]
    public async Task A_period_that_does_not_exist_is_a_404_with_its_own_code()
    {
        var (admin, company) = await WorkingAsync();

        using var response = await admin.GetAsync(PeriodUrl(999_999_999), company.Id());

        await response.ProblemAsync(HttpStatusCode.NotFound, "financial_period.not_found");
    }

    // --- making a period -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_period_is_made_in_a_year_of_the_company_and_found_at_the_address_the_answer_gives()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var code = AdminNames.Code("P1");

        using var response = await admin.PostAsync(
            Periods,
            new { financialYearId = year.Id(), sequenceNumber = 1, code, name = "First period", startDate = "2026-01-01", endDate = "2026-03-31" },
            company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var period = await response.ReadJsonAsync();
        period.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        period.Id().ShouldBeGreaterThan(999);
        period.GetProperty("financialYearId").GetInt64().ShouldBe(year.Id());
        period.Text("yearCode").ShouldBe(year.Text("code"));
        period.GetProperty("sequenceNumber").GetInt32().ShouldBe(1);
        period.Text("code").ShouldBe(code);
        period.Text("name").ShouldBe("First period");
        period.Text("startDate").ShouldBe("2026-01-01");
        period.Text("endDate").ShouldBe("2026-03-31");
        period.Text("status").ShouldBe("Draft");
        period.Flag("isActive").ShouldBeTrue();
        period.Flag("isDeleted").ShouldBeFalse();
        period.Version().ShouldBeGreaterThan(0u);
        period.IsNull("statusChangedAt").ShouldBeTrue();
        period.IsNull("modifiedAt").ShouldBeTrue();

        response.Headers.Location!.ToString().ShouldEndWith(PeriodUrl(period.Id()));
        using var found = await admin.GetAsync(response.Headers.Location.ToString(), company.Id());
        (await found.ReadJsonAsync()).ShouldBeTheSameRecordAs(period);
        (await admin.GetYearAsync(company.Id(), year.Id())).GetProperty("periodCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task A_period_made_without_a_number_is_the_next_one_in_its_year()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");

        var first = await admin.MakePeriodAsync(company.Id(), year.Id(), null, "2026-01-01", "2026-01-31");
        var second = await admin.MakePeriodAsync(company.Id(), year.Id(), null, "2026-02-01", "2026-02-28");
        var tenth = await admin.MakePeriodAsync(company.Id(), year.Id(), 10, "2026-10-01", "2026-10-31");
        var next = await admin.MakePeriodAsync(company.Id(), year.Id(), null, "2026-11-01", "2026-11-30");

        new[] { first, second, tenth, next }.Select(period => period.GetProperty("sequenceNumber").GetInt32()).ShouldBe([1, 2, 10, 11]);
    }

    [Fact]
    public async Task Nothing_a_request_says_can_name_the_company_of_a_new_period_or_move_it_to_another_year()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var foreignYear = await admin.MakeYearAsync(other.Id(), 2026, "none");

        using var response = await admin.PostAsync(
            Periods,
            $$"""{"financialYearId":{{year.Id()}},"sequenceNumber":1,"code":"{{AdminNames.Code("F")}}","name":"Forged","startDate":"2026-01-01","endDate":"2026-01-31","companyId":{{other.Id()}},"id":5}""",
            company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var period = await response.ReadJsonAsync();
        (await AdminDb.RowsAsync("SELECT company_id, financial_year_id FROM administration.financial_periods WHERE id = @id", ("id", period.Id())))[0]
            .ShouldBe([company.Id().ToString(CultureInfo.InvariantCulture), year.Id().ToString(CultureInfo.InvariantCulture)]);

        // A year of another company is a year that does not exist here.
        using var foreign = await admin.PostAsync(Periods, PeriodForm(foreignYear.Id(), 1, "2026-01-01", "2026-01-31"), company.Id());
        await foreign.ProblemAsync(HttpStatusCode.NotFound, "financial_year.not_found");

        // And a save never moves a period to another year, whatever it says.
        using var moved = await admin.PutAsync(
            PeriodUrl(period.Id()),
            $$"""{"financialYearId":{{foreignYear.Id()}},"sequenceNumber":1,"code":"{{period.Text("code")}}","name":"Stays","startDate":"2026-01-01","endDate":"2026-01-31","isActive":true,"version":{{period.Version()}}}""",
            company.Id());
        moved.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await moved.ReadJsonAsync()).GetProperty("financialYearId").GetInt64().ShouldBe(year.Id());
    }

    [Fact]
    public async Task A_period_of_a_year_that_is_deleted_or_does_not_exist_cannot_be_made()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
        (await admin.DeleteAsync(YearUrl(year.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var deleted = await admin.PostAsync(Periods, PeriodForm(year.Id(), 1, "2026-01-01", "2026-01-31"), company.Id());
        using var missing = await admin.PostAsync(Periods, PeriodForm(999_999_999, 1, "2026-01-01", "2026-01-31"), company.Id());

        await deleted.ProblemAsync(HttpStatusCode.NotFound, "financial_year.not_found");
        await missing.ProblemAsync(HttpStatusCode.NotFound, "financial_year.not_found");
    }

    [Theory]
    [InlineData("2025-12-31", "2026-06-30", "startDate")]
    [InlineData("2026-06-01", "2027-01-01", "endDate")]
    [InlineData("2027-01-01", "2027-01-31", "both")]
    public async Task A_period_must_lie_inside_its_year_and_the_refusal_is_reported_on_the_dates_that_are_outside(string start, string end, string outside)
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");

        using var response = await admin.PostAsync(Periods, PeriodForm(year.Id(), 1, start, end), company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.not_in_year");
        problem.FieldsOf().ShouldBe(outside == "both" ? ["endDate", "startDate"] : [outside]);
        problem.Text("detail").ShouldBe($"A period must lie inside financial year '{year.Text("name")}' (1 January 2026 to 31 December 2026).");
    }

    [Fact]
    public async Task A_period_may_be_one_day_long_and_may_start_and_end_with_its_year()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");

        await admin.MakePeriodAsync(company.Id(), year.Id(), 1, "2026-01-01", "2026-01-01");
        await admin.MakePeriodAsync(company.Id(), year.Id(), 2, "2026-12-31", "2026-12-31");
    }

    [Theory]
    [InlineData("2026-06-30", "2026-07-15")]
    [InlineData("2026-05-20", "2026-06-01")]
    [InlineData("2026-06-10", "2026-06-20")]
    [InlineData("2026-05-01", "2026-08-01")]
    public async Task Days_that_overlap_another_period_of_the_company_are_refused_on_the_date_fields_and_the_period_is_named(string start, string end)
    {
        var (admin, company, year, june) = await WithJuneAsync();

        using var response = await admin.PostAsync(Periods, PeriodForm(year.Id(), 7, start, end), company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "financial.period_overlap");
        problem.FieldsOf().ShouldBe(["endDate", "startDate"]);
        problem.FieldErrors("startDate").ShouldHaveSingleItem().ShouldContain("'June 2026' (1 June 2026 to 30 June 2026)");
        _ = june;
    }

    [Fact]
    public async Task Periods_that_touch_without_a_shared_day_are_fine_and_so_are_the_same_days_in_another_company()
    {
        var (admin, company, year, _) = await WithJuneAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var otherYear = await admin.MakeYearAsync(other.Id(), 2026, "none");

        await admin.MakePeriodAsync(company.Id(), year.Id(), 7, "2026-07-01", "2026-07-31");
        await admin.MakePeriodAsync(company.Id(), year.Id(), 5, "2026-05-01", "2026-05-31");
        await admin.MakePeriodAsync(other.Id(), otherYear.Id(), 6, "2026-06-01", "2026-06-30");
    }

    [Fact]
    public async Task A_code_or_a_number_that_a_live_period_of_the_year_has_is_refused_on_its_field_and_is_fine_in_another_year_or_once_that_period_is_deleted()
    {
        var (admin, company, year, june) = await WithJuneAsync();
        var otherYear = await admin.MakeYearAsync(company.Id(), 2027, "none");
        var code = june.Text("code")!;

        foreach (var attempt in new[] { code, code.ToLowerInvariant(), $" {code} " })
        {
            using var response = await admin.PostAsync(Periods, PeriodForm(year.Id(), 7, "2026-07-01", "2026-07-31", attempt), company.Id());
            (await response.ProblemAsync(HttpStatusCode.Conflict, "financial.code_taken")).FieldErrors("code").ShouldBe(["Another period of this financial year already has this code. Choose a different one."]);
        }

        using var number = await admin.PostAsync(Periods, PeriodForm(year.Id(), 6, "2026-07-01", "2026-07-31"), company.Id());
        (await number.ProblemAsync(HttpStatusCode.Conflict, "financial.sequence_taken")).FieldErrors("sequenceNumber").ShouldBe(["Another period of this financial year is already number 6. Choose a different number."]);

        using var elsewhere = await admin.PostAsync(Periods, PeriodForm(otherYear.Id(), 6, "2027-06-01", "2027-06-30", code), company.Id());
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Created, "codes and numbers are unique within a year, not across years");

        (await admin.DeleteAsync(PeriodUrl(june.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var again = await admin.PostAsync(Periods, PeriodForm(year.Id(), 6, "2026-06-01", "2026-06-30", code), company.Id());
        again.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("locked")]
    public async Task A_period_cannot_be_added_to_a_year_that_is_closed_or_locked_but_can_to_one_that_is_open(string state)
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        var open = await admin.MakeYearAsync(company.Id(), 2027, "none");
        await admin.MakePeriodAsync(company.Id(), open.Id(), 1, "2027-01-01", "2027-12-30");
        var lastDay = await admin.MakePeriodAsync(company.Id(), open.Id(), 2, "2027-12-31", "2027-12-31");
        await admin.DoAsync(YearUrl(open.Id()), "open", company.Id());

        // An open year takes periods (a draft one may still be deleted from it, and made again).
        (await admin.DeleteAsync(PeriodUrl(lastDay.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var late = await admin.MakePeriodAsync(company.Id(), open.Id(), 2, "2027-12-31", "2027-12-31", code: AdminNames.Code("X"), name: "Added to an open year");
        late.Text("status").ShouldBe("Draft");

        await admin.CloseAllPeriodsAsync(company.Id(), year);
        await admin.DoAsync(YearUrl(year.Id()), "close", company.Id());
        if (state == "locked")
        {
            await admin.DoAsync(YearUrl(year.Id()), "lock", company.Id());
        }

        using var response = await admin.PostAsync(Periods, PeriodForm(year.Id(), 9, "2026-01-02", "2026-01-02"), company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.edit_not_allowed");
        problem.Text("detail")!.ShouldContain($"is {state}: its periods can no longer be added, restored or changed");
    }

    public static TheoryData<string, object?, string> BrokenFields => new()
    {
        { "financialYearId", null, "Choose the financial year the period belongs to." },
        { "financialYearId", 0L, "Choose the financial year the period belongs to." },
        { "sequenceNumber", 0, "The period number is between 1 and 9999." },
        { "sequenceNumber", 10_000, "The period number is between 1 and 9999." },
        { "code", "", "Enter the financial period code." },
        { "code", "has space", "The code can use letters, digits, hyphens and underscores only." },
        { "code", "abcdefghijklmnopqrstuvwxyzabcde", "The code can have at most 30 characters." },
        { "name", "", "Enter the financial period name." },
        { "name", "nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn", "The name can have at most 200 characters." },
        { "startDate", null, "Enter the start date." },
        { "endDate", null, "Enter the end date." },
        { "endDate", "2026-05-31", "The end date cannot be before the start date." },
    };

    [Theory]
    [MemberData(nameof(BrokenFields))]
    public async Task Each_rule_is_reported_against_the_field_it_is_about_and_nothing_is_made(string field, object? value, string message)
    {
        var (admin, company, year, _) = await WithJuneAsync();
        var form = PeriodForm(year.Id(), 7, "2026-06-01", "2026-06-30", AdminNames.Code("Bad"));
        form[field] = value;

        using var response = await admin.PostAsync(Periods, form, company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldsOf().ShouldBe([field]);
        problem.FieldErrors(field).ShouldBe([message]);
    }

    // --- one period -------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_period_is_read_in_full_by_its_id_and_only_while_working_in_its_own_company()
    {
        var (admin, company, year, june) = await WithJuneAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());

        using var here = await admin.GetAsync(PeriodUrl(june.Id()), company.Id());
        using var there = await admin.GetAsync(PeriodUrl(june.Id()), other.Id());

        here.StatusCode.ShouldBe(HttpStatusCode.OK);
        var period = await here.ReadJsonAsync();
        period.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        period.Text("yearCode").ShouldBe(year.Text("code"));
        await there.ProblemAsync(HttpStatusCode.NotFound, "financial_period.not_found");
    }

    // --- saving ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_draft_period_is_saved_in_every_field_inside_its_year_and_never_moves_to_another_year()
    {
        var (admin, company, year, june) = await WithJuneAsync();
        var code = AdminNames.Code("NEW");

        using var response = await admin.PutAsync(PeriodUrl(june.Id()), Form(june, "Midsummer", "2026-06-05", "2026-07-10", code, 8), company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var saved = await response.ReadJsonAsync();
        saved.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        saved.Text("code").ShouldBe(code);
        saved.Text("name").ShouldBe("Midsummer");
        saved.GetProperty("sequenceNumber").GetInt32().ShouldBe(8);
        saved.Text("startDate").ShouldBe("2026-06-05");
        saved.Text("endDate").ShouldBe("2026-07-10");
        saved.GetProperty("financialYearId").GetInt64().ShouldBe(year.Id());
        saved.Version().ShouldNotBe(june.Version());
        saved.IsNull("modifiedAt").ShouldBeFalse();

        (await admin.GetPeriodAsync(company.Id(), june.Id())).ShouldBeTheSameRecordAs(saved);
    }

    [Fact]
    public async Task A_save_of_a_version_somebody_has_since_replaced_is_a_conflict_and_a_save_needs_the_version_and_the_number()
    {
        var (admin, company, _, june) = await WithJuneAsync();

        (await admin.PutAsync(PeriodUrl(june.Id()), Form(june, "By the first"), company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var second = await admin.PutAsync(PeriodUrl(june.Id()), Form(june, "By the second"), company.Id());
        await second.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        (await admin.GetPeriodAsync(company.Id(), june.Id())).Text("name").ShouldBe("By the first");

        var noVersion = Form(june);
        noVersion.Remove("version");
        noVersion.Remove("sequenceNumber");
        using var missing = await admin.PutAsync(PeriodUrl(june.Id()), noVersion, company.Id());
        var problem = await missing.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("version").ShouldBe(["Send the version of the financial period you are changing."]);
        problem.FieldErrors("sequenceNumber").ShouldBe(["Enter the period number."]);
    }

    [Fact]
    public async Task A_save_may_keep_its_own_code_and_number_and_days_but_not_take_another_periods_code_number_or_days_nor_leave_the_year()
    {
        var (admin, company, year, june) = await WithJuneAsync();
        var july = await admin.MakePeriodAsync(company.Id(), year.Id(), 7, "2026-07-01", "2026-07-31", AdminNames.Code("JUL"));

        (await admin.PutAsync(PeriodUrl(june.Id()), Form(june, "Same code, number and days", code: june.Text("code")!.ToLowerInvariant()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var code = await admin.PutAsync(PeriodUrl(july.Id()), Form(july, code: june.Text("code")!.ToUpperInvariant()), company.Id());
        await code.ProblemAsync(HttpStatusCode.Conflict, "financial.code_taken");

        using var number = await admin.PutAsync(PeriodUrl(july.Id()), Form(july, number: 6), company.Id());
        await number.ProblemAsync(HttpStatusCode.Conflict, "financial.sequence_taken");

        using var days = await admin.PutAsync(PeriodUrl(july.Id()), Form(july, start: "2026-06-30"), company.Id());
        await days.ProblemAsync(HttpStatusCode.Conflict, "financial.period_overlap");

        using var outside = await admin.PutAsync(PeriodUrl(july.Id()), Form(july, start: "2025-12-31"), company.Id());
        await outside.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.not_in_year");
    }

    [Fact]
    public async Task An_open_period_is_saved_with_a_new_name_and_nothing_else_and_a_request_that_changes_more_says_which_fields()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id());
        await admin.DoAsync(YearUrl(year.Id()), "open", company.Id());
        var january = year.GetProperty("periods")[0];
        var open = await admin.DoAsync(PeriodUrl(january.Id()), "open", company.Id());

        using var renamed = await admin.PutAsync(PeriodUrl(january.Id()), Form(open, "Opening month"), company.Id());
        renamed.StatusCode.ShouldBe(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync(Ct));
        var saved = await renamed.ReadJsonAsync();
        saved.Text("name").ShouldBe("Opening month");
        saved.Text("status").ShouldBe("Open");

        using var more = await admin.PutAsync(PeriodUrl(january.Id()), Form(saved, code: AdminNames.Code("C"), start: "2026-01-02", end: "2026-02-01", number: 5), company.Id());

        var problem = await more.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.edit_not_allowed");
        problem.FieldsOf().ShouldBe(["code", "endDate", "sequenceNumber", "startDate"]);
        problem.Text("detail")!.ShouldContain("is open: only its name can be changed");
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("locked")]
    public async Task A_closed_or_locked_period_cannot_be_saved_at_all(string state)
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.CloseAllPeriodsAsync(company.Id(), year);
        var first = year.PeriodIds()[0];
        var current = state == "closed" ? await admin.GetPeriodAsync(company.Id(), first) : await admin.DoAsync(PeriodUrl(first), "lock", company.Id());

        using var response = await admin.PutAsync(PeriodUrl(first), Form(current, "Renamed"), company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.edit_not_allowed");
        problem.Text("detail")!.ShouldEndWith($"is {state} and cannot be changed.");
    }

    // --- switching on and off ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_period_is_switched_off_and_on_without_a_version_and_each_switch_is_one_named_entry_about_that_period_and_asking_twice_writes_nothing()
    {
        var (admin, company, year, june) = await WithJuneAsync();

        var off = await admin.DoAsync(PeriodUrl(june.Id()), "deactivate", company.Id());
        off.Flag("isActive").ShouldBeFalse();
        off.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        (await admin.DoAsync(PeriodUrl(june.Id()), "deactivate", company.Id())).Version().ShouldBe(off.Version(), "asking for what already is writes nothing");
        await admin.DoAsync(PeriodUrl(june.Id()), "activate", company.Id());
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfPeriodAsync(june.Id());
        entries.Select(entry => entry.Type).ShouldBe(["Create", "ChangeStatus", "ChangeStatus"]);
        entries[1].Description.ShouldBe("Deactivated Financial Period 'June 2026'");
        entries[1].Old!.Value.Flag("isActive").ShouldBeTrue();
        entries[1].New!.Value.Flag("isActive").ShouldBeFalse();
        entries[1].FinancialPeriodId.ShouldBe(june.Id());
        entries[1].Metadata!.Value.GetProperty("financialYearId").GetInt64().ShouldBe(year.Id());
    }

    [Fact]
    public async Task An_open_period_cannot_be_switched_off_by_the_endpoint_or_the_form()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id());
        await admin.DoAsync(YearUrl(year.Id()), "open", company.Id());
        var january = year.PeriodIds()[0];
        var open = await admin.DoAsync(PeriodUrl(january), "open", company.Id());

        using var endpoint = await admin.PostAsync($"{PeriodUrl(january)}/deactivate", company: company.Id());
        await endpoint.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.is_open");

        using var form = await admin.PutAsync(PeriodUrl(january), Form(open, active: false), company.Id());
        await form.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.is_open");

        (await admin.GetPeriodAsync(company.Id(), january)).Flag("isActive").ShouldBeTrue();
        await admin.DoAsync(PeriodUrl(january), "close", company.Id());
        (await admin.DoAsync(PeriodUrl(january), "deactivate", company.Id())).Flag("isActive").ShouldBeFalse();
    }

    // --- deleting and bringing back ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_draft_period_is_deleted_and_comes_back_as_it_was_and_asking_twice_is_not_an_error()
    {
        var (admin, company, year, june) = await WithJuneAsync();

        using var deleted = await admin.DeleteAsync(PeriodUrl(june.Id()), company.Id());
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.DeleteAsync(PeriodUrl(june.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await (await admin.GetAsync(PeriodUrl(june.Id()), company.Id())).ProblemAsync(HttpStatusCode.NotFound, "financial_period.not_found");
        (await admin.GetYearAsync(company.Id(), year.Id())).GetProperty("periodCount").GetInt32().ShouldBe(0);

        using var restored = await admin.PostAsync($"{PeriodUrl(june.Id())}/restore", company: company.Id());
        restored.StatusCode.ShouldBe(HttpStatusCode.OK, await restored.Content.ReadAsStringAsync(Ct));
        var period = await restored.ReadJsonAsync();
        period.PropertyNames().ShouldBe(DetailFields, ignoreOrder: true);
        period.Flag("isDeleted").ShouldBeFalse();
        period.Text("status").ShouldBe("Draft");
        (await admin.PostAsync($"{PeriodUrl(june.Id())}/restore", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        (await AdminLog.OfPeriodAsync(june.Id())).Select(entry => entry.Type).ShouldBe(["Create", "Delete", "Restore"]);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("closed")]
    public async Task Only_a_draft_period_can_be_deleted(string state)
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.OpenEverythingAsync(company.Id(), year);
        var first = year.PeriodIds()[0];
        if (state == "closed")
        {
            await admin.DoAsync(PeriodUrl(first), "close", company.Id());
        }

        using var response = await admin.DeleteAsync(PeriodUrl(first), company.Id());

        (await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.not_draft")).Text("detail")!.ShouldContain("has been opened");
        (await admin.GetPeriodAsync(company.Id(), first)).Flag("isDeleted").ShouldBeFalse();
    }

    [Fact]
    public async Task A_deleted_period_cannot_come_back_while_another_has_its_days_its_code_or_its_number_or_its_year_is_deleted()
    {
        var (admin, company, year, june) = await WithJuneAsync();
        (await admin.DeleteAsync(PeriodUrl(june.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var taker = await admin.MakePeriodAsync(company.Id(), year.Id(), 6, "2026-06-10", "2026-06-20", june.Text("code"));
        using var clash = await admin.PostAsync($"{PeriodUrl(june.Id())}/restore", company: company.Id());
        await clash.ProblemAsync(HttpStatusCode.Conflict, "financial.period_overlap");

        (await admin.DeleteAsync(PeriodUrl(taker.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var codeTaker = await admin.MakePeriodAsync(company.Id(), year.Id(), 9, "2026-09-01", "2026-09-30", june.Text("code")!.ToLowerInvariant());
        using var code = await admin.PostAsync($"{PeriodUrl(june.Id())}/restore", company: company.Id());
        await code.ProblemAsync(HttpStatusCode.Conflict, "financial.code_taken");

        (await admin.DeleteAsync(PeriodUrl(codeTaker.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await admin.MakePeriodAsync(company.Id(), year.Id(), 6, "2026-09-01", "2026-09-30");
        using var number = await admin.PostAsync($"{PeriodUrl(june.Id())}/restore", company: company.Id());
        await number.ProblemAsync(HttpStatusCode.Conflict, "financial.sequence_taken");
    }

    [Fact]
    public async Task A_period_of_a_deleted_year_cannot_be_restored_on_its_own_and_comes_back_with_its_year()
    {
        var (admin, company, year, june) = await WithJuneAsync();
        (await admin.DeleteAsync(YearUrl(year.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var alone = await admin.PostAsync($"{PeriodUrl(june.Id())}/restore", company: company.Id());
        var problem = await alone.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.year_deleted");
        problem.Text("detail")!.ShouldContain("which is deleted. Restore the year first.");

        (await admin.PostAsync($"{YearUrl(year.Id())}/restore", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.GetPeriodAsync(company.Id(), june.Id())).Flag("isDeleted").ShouldBeFalse();
    }

    // --- the list ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_is_a_page_of_summaries_of_this_companys_periods_in_the_order_of_the_calendar_with_the_code_of_each_ones_year()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        var next = await admin.MakeYearAsync(company.Id(), 2027, "quarterly");
        await admin.MakeYearAsync(other.Id(), 2026, "quarterly");

        using var response = await admin.GetAsync($"{Periods}?pageSize=50", company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.ReadJsonAsync();
        page.PropertyNames().ShouldBe(["items", "page", "pageSize", "totalCount", "totalPages", "hasPrevious", "hasNext"], ignoreOrder: true);
        page.GetProperty("totalCount").GetInt64().ShouldBe(8, "the other company's periods are not here");
        var items = page.GetProperty("items").EnumerateArray().ToList();
        items.ShouldAllBe(item => item.PropertyNames().SequenceEqual(SummaryFields));
        items.Select(item => item.Id()).ShouldBe([.. year.PeriodIds(), .. next.PeriodIds()], "by the first day, earliest first");
        items.Take(4).ShouldAllBe(item => item.Text("yearCode") == year.Text("code"));
        items.Skip(4).ShouldAllBe(item => item.Text("yearCode") == next.Text("code"));
    }

    [Fact]
    public async Task The_list_can_be_narrowed_to_one_year_by_state_and_by_where_the_period_is_in_its_life_cycle()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        var other = await admin.MakeYearAsync(company.Id(), 2027, "quarterly");
        var ids = year.PeriodIds();
        await admin.DoAsync(YearUrl(year.Id()), "open", company.Id());
        await admin.DoAsync(PeriodUrl(ids[0]), "open", company.Id());
        await admin.DoAsync(PeriodUrl(ids[1]), "open", company.Id());
        await admin.DoAsync(PeriodUrl(ids[1]), "close", company.Id());
        await admin.DoAsync(PeriodUrl(ids[2]), "deactivate", company.Id());
        (await admin.DeleteAsync(PeriodUrl(ids[3]), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        async Task<long[]> IdsAsync(string query)
        {
            using var response = await admin.GetAsync($"{Periods}?{query}", company.Id());
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Id())];
        }

        (await IdsAsync($"financialYearId={year.Id()}")).ShouldBe(ids[..3], "a deleted one is not listed");
        (await IdsAsync($"financialYearId={other.Id()}")).ShouldBe(other.PeriodIds());
        (await IdsAsync($"financialYearId={year.Id()}&lifecycle=Open")).ShouldBe([ids[0]]);
        (await IdsAsync($"financialYearId={year.Id()}&lifecycle=closed")).ShouldBe([ids[1]]);
        (await IdsAsync($"financialYearId={year.Id()}&lifecycle=Draft")).ShouldBe([ids[2]]);
        (await IdsAsync($"financialYearId={year.Id()}&status=inactive")).ShouldBe([ids[2]]);
        (await IdsAsync($"financialYearId={year.Id()}&status=active")).ShouldBe(ids[..2]);
        (await IdsAsync($"financialYearId={year.Id()}&status=deleted")).ShouldBe([ids[3]]);
        (await IdsAsync("financialYearId=987654321")).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_list_is_sorted_by_one_of_the_columns_it_offers_searched_and_paged()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        var ids = year.PeriodIds();

        async Task<long[]> IdsAsync(string query)
        {
            using var response = await admin.GetAsync($"{Periods}?{query}", company.Id());
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Id())];
        }

        (await IdsAsync("sortBy=sequenceNumber&sortDirection=desc")).ShouldBe([.. ids.Reverse()]);
        (await IdsAsync("sortBy=startDate&sortDirection=desc")).ShouldBe([.. ids.Reverse()]);
        (await IdsAsync("sortBy=code&sortDirection=desc")).ShouldBe([.. ids.Reverse()]);
        (await IdsAsync("sortBy=endDate")).ShouldBe(ids);
        (await IdsAsync("sortBy=name")).Length.ShouldBe(4);
        (await IdsAsync("sortBy=status")).Length.ShouldBe(4);
        (await IdsAsync("sortBy=isActive")).Length.ShouldBe(4);
        (await IdsAsync("sortBy=yearCode")).Length.ShouldBe(4);
        (await IdsAsync("sortBy=createdAt")).Length.ShouldBe(4);
        (await IdsAsync("sortBy=nothing")).ShouldBe(ids);

        (await IdsAsync("search=Quarter 3")).ShouldBe([ids[2]]);
        (await IdsAsync("search=2026-q4")).ShouldBe([ids[3]], "by code, whatever the case");
        (await IdsAsync($"search={Uri.EscapeDataString(year.Text("code")!.ToLowerInvariant())}")).ShouldBe(ids, "by the code of the year");
        (await IdsAsync("search=no such period")).ShouldBeEmpty();
        (await IdsAsync("page=2&pageSize=3")).ShouldBe([ids[3]]);
    }

    [Fact]
    public async Task Newest_first_is_the_year_made_last_with_its_periods_in_the_calendars_order()
    {
        var (admin, company) = await WorkingAsync();
        var older = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        var newer = await admin.MakeYearAsync(company.Id(), 2027, "quarterly");

        async Task<long[]> IdsAsync(string query)
        {
            using var response = await admin.GetAsync($"{Periods}?{query}", company.Id());
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Id())];
        }

        // A year's periods are made with it, in one save, so they share their moment and keep the calendar's order inside it.
        (await IdsAsync("sortBy=createdAt&sortDirection=desc")).ShouldBe([.. newer.PeriodIds(), .. older.PeriodIds()]);
        (await IdsAsync("sortBy=createdAt&sortDirection=asc")).ShouldBe([.. older.PeriodIds(), .. newer.PeriodIds()]);
    }

    [Fact]
    public async Task The_deleted_periods_can_be_read_with_the_one_deleted_last_first()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        var ids = year.PeriodIds();
        foreach (var index in new[] { 1, 3, 2 })
        {
            (await admin.DeleteAsync(PeriodUrl(ids[index]), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        async Task<long[]> IdsAsync(string direction)
        {
            using var response = await admin.GetAsync($"{Periods}?financialYearId={year.Id()}&status=deleted&sortBy=deletedAt&sortDirection={direction}", company.Id());
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return [.. (await response.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Id())];
        }

        (await IdsAsync("desc")).ShouldBe([ids[2], ids[3], ids[1]]);
        (await IdsAsync("asc")).ShouldBe([ids[1], ids[3], ids[2]]);
    }

    [Theory]
    [InlineData("status=sideways", "status", "The status is all, active, inactive or deleted.")]
    [InlineData("lifecycle=archived", "lifecycle", "The lifecycle is Draft, Open, Closed or Locked.")]
    public async Task A_status_or_lifecycle_that_is_not_one_is_a_400_on_that_field(string query, string field, string message)
    {
        var (admin, company) = await WorkingAsync();

        using var response = await admin.GetAsync($"{Periods}?{query}", company.Id());

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldErrors(field).ShouldBe([message]);
    }
}
