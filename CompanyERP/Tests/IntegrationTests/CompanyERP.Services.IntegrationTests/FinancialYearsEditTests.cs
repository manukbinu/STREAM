using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Changing a financial year: saving the form as far as its status allows, switching it on and off, deleting it with its periods and bringing it back, and what each of those
/// leaves in the activity log. The life cycle itself (open, close, lock, reopen) is <see cref="FinancialYearsLifecycleTests"/>.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FinancialYearsEditTests(PlatformFixture platform)
{
    private static Dictionary<string, object?> Form(JsonElement year, string? name = null, string? start = null, string? end = null, string? code = null, bool? active = null, uint? version = null) => new()
    {
        ["code"] = code ?? year.Text("code"),
        ["name"] = name ?? year.Text("name"),
        ["startDate"] = start ?? year.Text("startDate"),
        ["endDate"] = end ?? year.Text("endDate"),
        ["isActive"] = active ?? year.Flag("isActive"),
        ["version"] = version ?? year.Version(),
    };

    private async Task<(AdminPerson Admin, JsonElement Company)> WorkingAsync() => await FinancialKit.WorkingAsync(platform);

    // --- saving ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_draft_year_is_saved_in_every_field_and_the_answer_is_the_year_as_it_now_is()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var code = AdminNames.Code("New");

        using var response = await admin.PutAsync(YearUrl(made.Id()), Form(made, "Renamed", "2026-02-01", "2027-01-31", code, version: made.Version()), company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var saved = await response.ReadJsonAsync();
        saved.PropertyNames().ShouldBe(["id", "code", "name", "startDate", "endDate", "status", "isActive", "isDeleted", "periodCount", "statusChangedAt", "statusChangedByName", "version", "periods", "createdAt", "modifiedAt"], ignoreOrder: true);
        saved.Text("code").ShouldBe(code);
        saved.Text("name").ShouldBe("Renamed");
        saved.Text("startDate").ShouldBe("2026-02-01");
        saved.Text("endDate").ShouldBe("2027-01-31");
        saved.Version().ShouldNotBe(made.Version());
        saved.IsNull("modifiedAt").ShouldBeFalse();
        saved.GetProperty("periods").GetArrayLength().ShouldBe(0);

        (await admin.GetYearAsync(company.Id(), made.Id())).ShouldBeTheSameRecordAs(saved);
    }

    [Fact]
    public async Task A_save_never_moves_a_year_to_another_company_whatever_the_body_says()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var made = await admin.MakeYearAsync(company.Id(), 2026, "none");

        using var response = await admin.PutAsync(
            YearUrl(made.Id()),
            $$"""{"code":"{{made.Text("code")}}","name":"Stays","startDate":"2026-01-01","endDate":"2026-12-31","isActive":true,"version":{{made.Version()}},"companyId":{{other.Id()}}}""",
            company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        (await AdminDb.RowsAsync("SELECT company_id FROM administration.financial_years WHERE id = @id", ("id", made.Id())))[0][0].ShouldBe(company.Id().ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_save_of_a_version_somebody_has_since_replaced_is_a_conflict_and_changes_nothing()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "none");

        (await admin.PutAsync(YearUrl(made.Id()), Form(made, "By the first"), company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var second = await admin.PutAsync(YearUrl(made.Id()), Form(made, "By the second"), company.Id());

        await second.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        (await admin.GetYearAsync(company.Id(), made.Id())).Text("name").ShouldBe("By the first");
    }

    [Fact]
    public async Task A_change_that_lands_between_the_read_and_the_save_is_caught_by_the_database_or_waited_for()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "none");

        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                await AdminDb.ExecuteAsync(connection, transaction, "UPDATE administration.financial_years SET name = 'Changed elsewhere' WHERE id = @id", ("id", made.Id()));

                var save = admin.PutAsync(YearUrl(made.Id()), Form(made, "Lost the race"), company.Id());
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await save;
                await response.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
            }
        }

        (await AdminDb.RowsAsync("SELECT name FROM administration.financial_years WHERE id = @id", ("id", made.Id())))[0][0].ShouldBe("Changed elsewhere");
    }

    [Fact]
    public async Task A_save_needs_the_version_it_was_based_on()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var form = Form(made);
        form.Remove("version");

        using var response = await admin.PutAsync(YearUrl(made.Id()), form, company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("version").ShouldBe(["Send the version of the financial year you are changing."]);
    }

    [Theory]
    [InlineData("code", "", "Enter the financial year code.")]
    [InlineData("code", "has space", "The code can use letters, digits, hyphens and underscores only.")]
    [InlineData("name", "", "Enter the financial year name.")]
    [InlineData("endDate", "2025-12-31", "The end date must be after the start date.")]
    public async Task A_save_has_the_same_rules_as_making_one(string field, string value, string message)
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var form = Form(made);
        form[field] = value;

        using var response = await admin.PutAsync(YearUrl(made.Id()), form, company.Id());

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldErrors(field).ShouldBe([message]);
    }

    [Fact]
    public async Task A_save_may_keep_its_own_code_in_any_case_but_not_take_another_years()
    {
        var (admin, company) = await WorkingAsync();
        var one = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var other = await admin.MakeYearAsync(company.Id(), 2027, "none");

        using var sameCase = await admin.PutAsync(YearUrl(one.Id()), Form(one, "Same code", code: one.Text("code")!.ToLowerInvariant()), company.Id());
        sameCase.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = await sameCase.ReadJsonAsync();

        using var taken = await admin.PutAsync(YearUrl(one.Id()), Form(saved, "Takes the code", code: other.Text("code")!.ToUpperInvariant()), company.Id());

        var problem = await taken.ProblemAsync(HttpStatusCode.Conflict, "financial.code_taken");
        problem.FieldErrors("code").ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_save_may_not_overlap_another_year_but_may_keep_the_days_it_has_and_move_to_free_ones()
    {
        var (admin, company) = await WorkingAsync();
        var first = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var second = await admin.MakeYearAsync(company.Id(), 2027, "none");

        using var kept = await admin.PutAsync(YearUrl(first.Id()), Form(first, "Same days"), company.Id());
        kept.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var clash = await admin.PutAsync(YearUrl(second.Id()), Form(second, start: "2026-12-31", end: "2027-12-31"), company.Id());
        var problem = await clash.ProblemAsync(HttpStatusCode.Conflict, "financial.year_overlap");
        problem.FieldsOf().ShouldBe(["endDate", "startDate"]);

        using var moved = await admin.PutAsync(YearUrl(second.Id()), Form(second, start: "2028-01-01", end: "2028-12-31"), company.Id());
        moved.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task New_days_that_would_leave_a_period_outside_the_year_are_refused_on_the_date_that_cuts_it_and_the_period_is_named()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026);

        using var shorter = await admin.PutAsync(YearUrl(made.Id()), Form(made, end: "2026-11-30"), company.Id());
        using var later = await admin.PutAsync(YearUrl(made.Id()), Form(made, start: "2026-01-02"), company.Id());
        using var both = await admin.PutAsync(YearUrl(made.Id()), Form(made, start: "2026-02-01", end: "2026-10-31"), company.Id());

        var end = await shorter.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.not_in_year");
        end.FieldsOf().ShouldBe(["endDate"]);
        end.FieldErrors("endDate").ShouldHaveSingleItem().ShouldContain("December 2026");

        var start = await later.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.not_in_year");
        start.FieldsOf().ShouldBe(["startDate"]);
        start.FieldErrors("startDate").ShouldHaveSingleItem().ShouldContain("January 2026");

        (await both.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.not_in_year")).FieldsOf().Length.ShouldBeGreaterThan(0);

        var unchanged = await admin.GetYearAsync(company.Id(), made.Id());
        unchanged.Text("startDate").ShouldBe("2026-01-01");
        unchanged.Text("endDate").ShouldBe("2026-12-31");
    }

    [Fact]
    public async Task Wider_days_are_fine_and_so_are_new_days_once_the_periods_that_would_be_outside_are_deleted()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026);

        using var wider = await admin.PutAsync(YearUrl(made.Id()), Form(made, start: "2025-12-01", end: "2027-01-31"), company.Id());
        wider.StatusCode.ShouldBe(HttpStatusCode.OK, await wider.Content.ReadAsStringAsync(Ct));
        var widened = await wider.ReadJsonAsync();

        // December is the last period; delete it, and the year may end in November.
        var december = widened.PeriodIds()[^1];
        (await admin.DeleteAsync(PeriodUrl(december), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var shorter = await admin.PutAsync(YearUrl(made.Id()), Form(widened, end: "2026-11-30"), company.Id());
        shorter.StatusCode.ShouldBe(HttpStatusCode.OK, await shorter.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task An_open_year_is_saved_with_a_new_name_and_nothing_else_and_a_request_that_changes_more_says_which_fields()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026);
        var open = await admin.DoAsync(YearUrl(made.Id()), "open", company.Id());

        using var renamed = await admin.PutAsync(YearUrl(made.Id()), Form(open, "Only the name"), company.Id());
        renamed.StatusCode.ShouldBe(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync(Ct));
        var saved = await renamed.ReadJsonAsync();
        saved.Text("name").ShouldBe("Only the name");
        saved.Text("status").ShouldBe("Open");

        using var more = await admin.PutAsync(YearUrl(made.Id()), Form(saved, "Again", code: AdminNames.Code("C"), start: "2026-01-02", end: "2027-01-01"), company.Id());

        var problem = await more.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.edit_not_allowed");
        problem.FieldsOf().ShouldBe(["code", "endDate", "startDate"]);
        problem.Text("detail")!.ShouldContain("is open: only its name can be changed");
        (await admin.GetYearAsync(company.Id(), made.Id())).Text("name").ShouldBe("Only the name");
    }

    [Theory]
    [InlineData("close")]
    [InlineData("lock")]
    public async Task A_closed_or_locked_year_cannot_be_saved_at_all(string state)
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026);
        await admin.CloseAllPeriodsAsync(company.Id(), made);
        var current = await admin.DoAsync(YearUrl(made.Id()), "close", company.Id());
        if (state == "lock")
        {
            current = await admin.DoAsync(YearUrl(made.Id()), "lock", company.Id());
        }

        using var response = await admin.PutAsync(YearUrl(made.Id()), Form(current, "Renamed"), company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.edit_not_allowed");
        problem.Text("detail")!.ShouldEndWith($"is {(state == "close" ? "closed" : "locked")} and cannot be changed.");
        (await admin.GetYearAsync(company.Id(), made.Id())).Text("name").ShouldBe(made.Text("name"));
    }

    // --- switching on and off ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_year_is_switched_off_and_on_without_a_version_and_each_switch_is_one_named_entry_in_the_log_and_asking_twice_writes_nothing()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "none");

        var off = await admin.DoAsync(YearUrl(made.Id()), "deactivate", company.Id());
        off.Flag("isActive").ShouldBeFalse();
        off.PropertyNames().ShouldBe(["id", "code", "name", "startDate", "endDate", "status", "isActive", "isDeleted", "periodCount", "statusChangedAt", "statusChangedByName", "version", "periods", "createdAt", "modifiedAt"], ignoreOrder: true);

        var offAgain = await admin.DoAsync(YearUrl(made.Id()), "deactivate", company.Id());
        offAgain.Version().ShouldBe(off.Version(), "asking for what already is writes nothing");

        await admin.DoAsync(YearUrl(made.Id()), "activate", company.Id());
        await admin.DoAsync(YearUrl(made.Id()), "activate", company.Id());
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfRecordAsync("FinancialYear", made.Id());
        entries.Select(entry => entry.Type).ShouldBe(["Create", "ChangeStatus", "ChangeStatus"]);
        entries[1].Description.ShouldBe($"Deactivated Financial Year '{made.Text("name")}'");
        entries[1].Old!.Value.Flag("isActive").ShouldBeTrue();
        entries[1].New!.Value.Flag("isActive").ShouldBeFalse();
        entries[2].Description.ShouldBe($"Activated Financial Year '{made.Text("name")}'");
    }

    [Fact]
    public async Task An_open_year_cannot_be_switched_off_by_the_endpoint_or_the_form_but_a_closed_one_can()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026);
        await admin.DoAsync(YearUrl(made.Id()), "open", company.Id());

        using var endpoint = await admin.PostAsync($"{YearUrl(made.Id())}/deactivate", company: company.Id());
        (await endpoint.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.is_open")).Text("detail")!.ShouldContain("is open");

        var current = await admin.GetYearAsync(company.Id(), made.Id());
        using var form = await admin.PutAsync(YearUrl(made.Id()), Form(current, active: false), company.Id());
        await form.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.is_open");

        (await admin.GetYearAsync(company.Id(), made.Id())).Flag("isActive").ShouldBeTrue();

        // Asking for the state it already has is not an error, even while it is open.
        (await admin.DoAsync(YearUrl(made.Id()), "activate", company.Id())).Flag("isActive").ShouldBeTrue();

        await admin.CloseAllPeriodsAsync(company.Id(), await admin.GetYearAsync(company.Id(), made.Id()));
        await admin.DoAsync(YearUrl(made.Id()), "close", company.Id());
        (await admin.DoAsync(YearUrl(made.Id()), "deactivate", company.Id())).Flag("isActive").ShouldBeFalse();
    }

    // --- deleting and bringing back -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_draft_year_is_deleted_with_its_periods_and_comes_back_with_them_and_asking_twice_is_not_an_error()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");

        using var deleted = await admin.DeleteAsync(YearUrl(made.Id()), company.Id());
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await deleted.Content.ReadAsStringAsync(Ct)).ShouldBeEmpty();
        (await admin.DeleteAsync(YearUrl(made.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await AdminDb.RowsAsync("SELECT count(*) FROM administration.financial_periods WHERE financial_year_id = @id AND is_deleted = true", ("id", made.Id())))[0][0].ShouldBe("4");
        (await AdminDb.RowsAsync("SELECT count(DISTINCT deleted_at) FROM administration.financial_periods WHERE financial_year_id = @id", ("id", made.Id())))[0][0].ShouldBe("1", "all went in the same save");

        using var list = await admin.GetAsync($"{Periods}?financialYearId={made.Id()}&status=deleted", company.Id());
        (await list.ReadJsonAsync()).GetProperty("totalCount").GetInt64().ShouldBe(4, "the periods are found among the deleted ones, with their year");

        using var restored = await admin.PostAsync($"{YearUrl(made.Id())}/restore", company: company.Id());
        restored.StatusCode.ShouldBe(HttpStatusCode.OK, await restored.Content.ReadAsStringAsync(Ct));
        var year = await restored.ReadJsonAsync();
        year.Flag("isDeleted").ShouldBeFalse();
        year.Text("status").ShouldBe("Draft");
        year.GetProperty("periods").GetArrayLength().ShouldBe(4);
        year.GetProperty("periods").EnumerateArray().ShouldAllBe(period => !period.Flag("isDeleted"));

        (await admin.PostAsync($"{YearUrl(made.Id())}/restore", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_period_that_was_deleted_on_its_own_before_stays_deleted_when_its_year_is_deleted_and_restored()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        var ids = made.PeriodIds();
        (await admin.DeleteAsync(PeriodUrl(ids[3]), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await admin.DeleteAsync(YearUrl(made.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var restored = await admin.PostAsync($"{YearUrl(made.Id())}/restore", company: company.Id());

        (await restored.ReadJsonAsync()).PeriodIds().ShouldBe(ids[..3], "the one deleted earlier on its own was not deleted with the year");
        (await admin.GetPeriodAsync(company.Id(), ids[0])).Flag("isDeleted").ShouldBeFalse();
        (await admin.GetAsync(PeriodUrl(ids[3]), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("close")]
    [InlineData("lock")]
    public async Task Only_a_draft_can_be_deleted_and_the_refusal_says_so_and_nothing_is_deleted(string state)
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026);
        await admin.OpenEverythingAsync(company.Id(), made);
        if (state != "open")
        {
            foreach (var id in made.PeriodIds())
            {
                await admin.DoAsync(PeriodUrl(id), "close", company.Id());
            }

            await admin.DoAsync(YearUrl(made.Id()), "close", company.Id());
        }

        if (state == "lock")
        {
            await admin.DoAsync(YearUrl(made.Id()), "lock", company.Id());
        }

        using var response = await admin.DeleteAsync(YearUrl(made.Id()), company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.not_draft");
        problem.Text("detail")!.ShouldContain("has been opened");
        (await admin.GetYearAsync(company.Id(), made.Id())).GetProperty("periods").GetArrayLength().ShouldBe(12);
    }

    [Fact]
    public async Task A_deleted_year_cannot_come_back_while_another_has_its_code_or_its_days()
    {
        var (admin, company) = await WorkingAsync();
        var code = AdminNames.Code("Taken");
        var first = await admin.MakeYearAsync(company.Id(), 2026, "none", code);
        (await admin.DeleteAsync(YearUrl(first.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await admin.MakeYearAsync(company.Id(), 2027, "none", code.ToLowerInvariant());
        using var clashOnCode = await admin.PostAsync($"{YearUrl(first.Id())}/restore", company: company.Id());
        (await clashOnCode.ProblemAsync(HttpStatusCode.Conflict, "financial.code_taken")).FieldErrors("code").ShouldNotBeEmpty();

        var lonely = await admin.MakeYearAsync(company.Id(), 2030, "none");
        (await admin.DeleteAsync(YearUrl(lonely.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await admin.MakeYearAsync(company.Id(), 2030, "none");

        using var clashOnDays = await admin.PostAsync($"{YearUrl(lonely.Id())}/restore", company: company.Id());
        (await clashOnDays.ProblemAsync(HttpStatusCode.Conflict, "financial.year_overlap")).FieldsOf().ShouldBe(["endDate", "startDate"]);
    }

    [Fact]
    public async Task A_year_deleted_and_made_again_with_the_same_days_and_periods_does_not_clash_with_the_one_that_was_deleted()
    {
        var (admin, company) = await WorkingAsync();
        var first = await admin.MakeYearAsync(company.Id(), 2026);
        (await admin.DeleteAsync(YearUrl(first.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var again = await admin.MakeYearAsync(company.Id(), 2026);

        again.GetProperty("periods").GetArrayLength().ShouldBe(12, "the periods of the deleted year hold no days and no codes any more");
    }

    // --- the activity log ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Making_and_changing_a_year_and_its_periods_leave_entries_filed_under_its_company_with_the_old_and_new_values()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        using var saved = await admin.PutAsync(YearUrl(made.Id()), Form(made, "Renamed year"), company.Id());
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfRecordAsync("FinancialYear", made.Id());

        entries.Select(entry => entry.Type).ShouldBe(["Create", "Update"]);
        entries[0].Description.ShouldBe($"Created FinancialYear '{made.Text("name")}'");
        entries[0].Module.ShouldBe("Administration");
        entries[0].Section.ShouldBe("Basic");
        entries[0].UserId.ShouldBe(admin.UserId);
        entries[0].CompanyId.ShouldBe(company.Id());
        entries[0].FinancialPeriodId.ShouldBeNull("a year is not a period");
        entries[0].New!.Value.Text("status").ShouldBe("Draft");
        entries[0].New!.Value.Text("startDate").ShouldBe("2026-01-01");
        entries[0].New!.Value.TryGetProperty("normalizedCode", out _).ShouldBeFalse();
        entries[0].New!.Value.TryGetProperty("statusChangedAt", out _).ShouldBeFalse();
        entries[1].Old!.Value.Text("name").ShouldBe(made.Text("name"));
        entries[1].New!.Value.Text("name").ShouldBe("Renamed year");
        entries[1].New!.Value.PropertyNames().ShouldBe(["name"], "only what changed");

        // Each of its periods was made in the same save, and each entry is about that period.
        foreach (var periodId in made.PeriodIds())
        {
            var periodEntries = await AdminLog.OfPeriodAsync(periodId);
            var created = periodEntries.ShouldHaveSingleItem();
            created.Type.ShouldBe("Create");
            created.Entity.ShouldBe("FinancialPeriod");
            created.FinancialPeriodId.ShouldBe(periodId, "the entry of a period carries that period's id");
            created.CompanyId.ShouldBe(company.Id());
        }
    }

    [Fact]
    public async Task Deleting_and_restoring_a_year_are_entries_of_the_year_and_of_each_period()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        (await admin.DeleteAsync(YearUrl(made.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.PostAsync($"{YearUrl(made.Id())}/restore", company: company.Id())).StatusCode.ShouldBe(HttpStatusCode.OK);
        await platform.FlushOutboxesAsync();

        (await AdminLog.OfRecordAsync("FinancialYear", made.Id())).Select(entry => entry.Type).ShouldBe(["Create", "Delete", "Restore"]);
        foreach (var periodId in made.PeriodIds())
        {
            (await AdminLog.OfPeriodAsync(periodId)).Select(entry => entry.Type).ShouldBe(["Create", "Delete", "Restore"]);
        }
    }
}
