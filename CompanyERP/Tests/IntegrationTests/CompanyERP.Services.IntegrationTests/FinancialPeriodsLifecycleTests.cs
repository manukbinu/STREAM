using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The life cycle of a financial period over HTTP: opening it in an open year, closing, locking, and reopening a closed or a locked one, each with its own permission, the
/// year each step depends on, the reason a reopening needs, and every action written to the activity log by the period itself, about that period.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FinancialPeriodsLifecycleTests(PlatformFixture platform)
{
    private async Task<(AdminPerson Admin, JsonElement Company)> WorkingAsync() => await FinancialKit.WorkingAsync(platform);

    private static string StatusOf(JsonElement record) => record.Text("status")!;

    /// <summary>A year of four quarters, Open, with its periods Draft.</summary>
    private static async Task<JsonElement> OpenYearAsync(AdminPerson admin, long companyId, int calendarYear = 2026)
    {
        var year = await admin.MakeYearAsync(companyId, calendarYear, "quarterly");
        await admin.DoAsync(YearUrl(year.Id()), "open", companyId);
        return await admin.GetYearAsync(companyId, year.Id());
    }

    // --- opening ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_period_is_opened_while_its_year_is_open_and_the_answer_says_who_and_when()
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var first = year.PeriodIds()[0];

        var before = TimeProvider.System.GetUtcNow();
        using var response = await admin.PostAsync($"{PeriodUrl(first)}/open", company: company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var opened = await response.ReadJsonAsync();
        StatusOf(opened).ShouldBe("Open");
        opened.Text("statusChangedByName").ShouldBe($"Test {admin.Username}");
        DateTimeOffset.Parse(opened.Text("statusChangedAt")!, CultureInfo.InvariantCulture).ShouldBeInRange(before.AddSeconds(-2), TimeProvider.System.GetUtcNow().AddSeconds(2));
        (await AdminDb.RowsAsync("SELECT status_changed_by FROM administration.financial_periods WHERE id = @id", ("id", first)))[0][0].ShouldBe(admin.UserId.ToString(CultureInfo.InvariantCulture));
        (await admin.GetPeriodAsync(company.Id(), year.PeriodIds()[1])).Text("status").ShouldBe("Draft", "its neighbours are untouched");
    }

    [Fact]
    public async Task A_period_cannot_be_opened_while_its_year_is_a_draft_and_the_message_says_which_year_to_open_first()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");

        using var response = await admin.PostAsync($"{PeriodUrl(year.PeriodIds()[0])}/open", company: company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.year_not_open");
        problem.Text("detail").ShouldBe($"Period 'Quarter 1 2026' cannot be opened: financial year '{year.Text("name")}' is draft. Open the year first.");
        (await admin.GetPeriodAsync(company.Id(), year.PeriodIds()[0])).Text("status").ShouldBe("Draft");
    }

    [Fact]
    public async Task Opening_a_period_that_is_not_a_draft_is_a_conflict_the_application_already_knows()
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var first = year.PeriodIds()[0];
        await admin.DoAsync(PeriodUrl(first), "open", company.Id());

        using var again = await admin.PostAsync($"{PeriodUrl(first)}/open", company: company.Id());

        (await again.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record")).Text("detail")!.ShouldContain("is open, so it cannot be opened");
    }

    // --- closing and locking ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_open_period_is_closed_and_a_closed_one_locked_each_by_its_own_endpoint()
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var first = year.PeriodIds()[0];
        await admin.DoAsync(PeriodUrl(first), "open", company.Id());

        var closed = await admin.DoAsync(PeriodUrl(first), "close", company.Id());
        StatusOf(closed).ShouldBe("Closed");
        closed.Version().ShouldBeGreaterThan(0u);

        var locked = await admin.DoAsync(PeriodUrl(first), "lock", company.Id());
        StatusOf(locked).ShouldBe("Locked");
        locked.PropertyNames().ShouldBe(["id", "financialYearId", "yearCode", "sequenceNumber", "code", "name", "startDate", "endDate", "status", "isActive", "isDeleted", "statusChangedAt", "statusChangedByName", "version", "createdAt", "modifiedAt"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("draft", "close")]
    [InlineData("draft", "lock")]
    [InlineData("open", "lock")]
    [InlineData("closed", "close")]
    [InlineData("closed", "open")]
    [InlineData("locked", "lock")]
    [InlineData("locked", "close")]
    public async Task An_action_that_the_status_of_the_period_does_not_allow_is_a_conflict_and_changes_nothing(string state, string action)
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var id = year.PeriodIds()[0];
        if (state != "draft")
        {
            await admin.DoAsync(PeriodUrl(id), "open", company.Id());
        }

        if (state is "closed" or "locked")
        {
            await admin.DoAsync(PeriodUrl(id), "close", company.Id());
        }

        if (state == "locked")
        {
            await admin.DoAsync(PeriodUrl(id), "lock", company.Id());
        }

        var before = await admin.GetPeriodAsync(company.Id(), id);
        using var response = await admin.PostAsync($"{PeriodUrl(id)}/{action}", company: company.Id());

        await response.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        (await admin.GetPeriodAsync(company.Id(), id)).Version().ShouldBe(before.Version());
    }

    // --- reopening -----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_closed_period_is_reopened_for_a_reason_while_its_year_is_open()
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var id = year.PeriodIds()[1];
        await admin.DoAsync(PeriodUrl(id), "open", company.Id());
        await admin.DoAsync(PeriodUrl(id), "close", company.Id());

        var reopened = await admin.DoAsync(PeriodUrl(id), "reopen", company.Id(), new { reason = "A late supplier invoice" });

        StatusOf(reopened).ShouldBe("Open");
    }

    [Fact]
    public async Task A_closed_period_cannot_be_reopened_while_its_year_is_closed_and_the_message_says_to_open_the_year()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.CloseAllPeriodsAsync(company.Id(), year);
        await admin.DoAsync(YearUrl(year.Id()), "close", company.Id());
        var id = year.PeriodIds()[0];

        using var response = await admin.PostAsync($"{PeriodUrl(id)}/reopen", new { reason = "Because" }, company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.year_not_open");
        problem.Text("detail").ShouldBe($"Period 'Quarter 1 2026' cannot be reopened: financial year '{year.Text("name")}' is closed. Open the year first.");
        StatusOf(await admin.GetPeriodAsync(company.Id(), id)).ShouldBe("Closed");

        await admin.DoAsync(YearUrl(year.Id()), "reopen", company.Id(), new { reason = "To correct a period" });
        StatusOf(await admin.DoAsync(PeriodUrl(id), "reopen", company.Id(), new { reason = "A correction" })).ShouldBe("Open");
    }

    [Fact]
    public async Task A_locked_period_cannot_be_reopened_while_its_year_is_locked_but_can_once_the_year_is_open()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.CloseAllPeriodsAsync(company.Id(), year);
        await admin.DoAsync(YearUrl(year.Id()), "close", company.Id());
        await admin.DoAsync(YearUrl(year.Id()), "lock", company.Id());
        var id = year.PeriodIds()[0];

        using var refused = await admin.PostAsync($"{PeriodUrl(id)}/reopen", new { reason = "Because" }, company.Id());
        (await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.year_locked")).Text("detail")
            .ShouldBe($"Period 'Quarter 1 2026' cannot be reopened: financial year '{year.Text("name")}' is locked. Reopen the year first.");
        StatusOf(await admin.GetPeriodAsync(company.Id(), id)).ShouldBe("Locked");

        await admin.DoAsync(YearUrl(year.Id()), "reopen", company.Id(), new { reason = "A restatement" });
        StatusOf(await admin.DoAsync(PeriodUrl(id), "reopen", company.Id(), new { reason = "A restatement" })).ShouldBe("Open");
    }

    [Fact]
    public async Task A_locked_period_may_be_reopened_while_its_year_is_only_closed_and_then_the_year_cannot_be_locked_until_the_period_is_closed_again()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.CloseAllPeriodsAsync(company.Id(), year);
        var id = year.PeriodIds()[0];
        await admin.DoAsync(PeriodUrl(id), "lock", company.Id());
        await admin.DoAsync(YearUrl(year.Id()), "close", company.Id());

        var reopened = await admin.DoAsync(PeriodUrl(id), "reopen", company.Id(), new { reason = "An audit adjustment" });
        StatusOf(reopened).ShouldBe("Open");

        using var lockYear = await admin.PostAsync($"{YearUrl(year.Id())}/lock", company: company.Id());
        (await lockYear.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.periods_not_closed")).Text("detail")!.ShouldContain("is open");

        await admin.DoAsync(PeriodUrl(id), "close", company.Id());
        StatusOf(await admin.DoAsync(YearUrl(year.Id()), "lock", company.Id())).ShouldBe("Locked");
    }

    [Fact]
    public async Task Which_permission_a_reopening_needs_depends_on_the_status_of_the_period_and_each_is_enough_for_its_own()
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var ids = year.PeriodIds();
        foreach (var id in ids.Take(2))
        {
            await admin.DoAsync(PeriodUrl(id), "open", company.Id());
            await admin.DoAsync(PeriodUrl(id), "close", company.Id());
        }

        await admin.DoAsync(PeriodUrl(ids[1]), "lock", company.Id());

        var onlyReopen = await AdminPerson.CreateAsync(platform, PeriodPermission("view"), PeriodPermission("reopen"));
        onlyReopen.UseCompany(company.Id());
        var onlyReopenLocked = await AdminPerson.CreateAsync(platform, PeriodPermission("view"), PeriodPermission("reopen-locked"));
        onlyReopenLocked.UseCompany(company.Id());

        using var lockedByReopen = await onlyReopen.PostAsync($"{PeriodUrl(ids[1])}/reopen", new { reason = "Because" }, company.Id());
        (await lockedByReopen.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied")).Text("detail").ShouldBe("You may not reopen a locked financial period.");

        using var closedByLocked = await onlyReopenLocked.PostAsync($"{PeriodUrl(ids[0])}/reopen", new { reason = "Because" }, company.Id());
        (await closedByLocked.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied")).Text("detail").ShouldBe("You may not reopen a closed financial period.");

        StatusOf(await onlyReopen.DoAsync(PeriodUrl(ids[0]), "reopen", company.Id(), new { reason = "Because" })).ShouldBe("Open");
        StatusOf(await onlyReopenLocked.DoAsync(PeriodUrl(ids[1]), "reopen", company.Id(), new { reason = "Because" })).ShouldBe("Open");
    }

    [Fact]
    public async Task Somebody_who_holds_neither_reopening_permission_is_refused_before_anything_is_read()
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var id = year.PeriodIds()[0];
        await admin.DoAsync(PeriodUrl(id), "open", company.Id());
        await admin.DoAsync(PeriodUrl(id), "close", company.Id());
        var person = await AdminPerson.CreateAsync(platform, [.. PeriodPermissions.Where(code => !code.EndsWith("reopen", StringComparison.Ordinal) && !code.EndsWith("reopen-locked", StringComparison.Ordinal))]);
        person.UseCompany(company.Id());

        using var existing = await person.PostAsync($"{PeriodUrl(id)}/reopen", new { reason = "Because" }, company.Id());
        using var missing = await person.PostAsync($"{PeriodUrl(999_999_999)}/reopen", new { reason = "Because" }, company.Id());

        (await existing.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied")).Text("detail").ShouldBe((await missing.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied")).Text("detail"));
        StatusOf(await admin.GetPeriodAsync(company.Id(), id)).ShouldBe("Closed");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Reopening_needs_a_reason_and_the_refusal_is_a_400_on_the_reason_field(string? reason)
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var id = year.PeriodIds()[0];
        await admin.DoAsync(PeriodUrl(id), "open", company.Id());
        await admin.DoAsync(PeriodUrl(id), "close", company.Id());

        using var response = await admin.PostAsync($"{PeriodUrl(id)}/reopen", reason is null ? new { } : new { reason }, company.Id());
        using var noBody = await admin.PostAsync($"{PeriodUrl(id)}/reopen", company: company.Id());
        using var tooLong = await admin.PostAsync($"{PeriodUrl(id)}/reopen", new { reason = new string('r', 501) }, company.Id());

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "financial.reason_required")).FieldErrors("reason").ShouldBe(["Give the reason for reopening."]);
        await noBody.ProblemAsync(HttpStatusCode.BadRequest, "financial.reason_required");
        (await tooLong.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("reason").ShouldBe(["The reason can have at most 500 characters."]);
        StatusOf(await admin.GetPeriodAsync(company.Id(), id)).ShouldBe("Closed");
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("open")]
    public async Task A_period_that_is_neither_closed_nor_locked_cannot_be_reopened(string state)
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var id = year.PeriodIds()[0];
        if (state == "open")
        {
            await admin.DoAsync(PeriodUrl(id), "open", company.Id());
        }

        using var response = await admin.PostAsync($"{PeriodUrl(id)}/reopen", new { reason = "Because" }, company.Id());

        await response.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
    }

    // --- the activity log -----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_action_of_the_life_cycle_is_one_named_entry_about_the_period_with_the_old_and_new_status_the_year_it_is_in_and_for_a_reopening_the_reason()
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var id = year.PeriodIds()[2];
        await admin.DoAsync(PeriodUrl(id), "open", company.Id());
        await admin.DoAsync(PeriodUrl(id), "close", company.Id());
        await admin.DoAsync(PeriodUrl(id), "lock", company.Id());
        await admin.DoAsync(PeriodUrl(id), "reopen", company.Id(), new { reason = "A restatement of the third quarter" });
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfPeriodAsync(id);

        entries.Select(entry => entry.Type).ShouldBe(["Create", "OpenFinancialPeriod", "CloseFinancialPeriod", "LockFinancialPeriod", "ReopenFinancialPeriod"], "one action, one entry");
        entries.ShouldAllBe(entry => entry.FinancialPeriodId == id && entry.CompanyId == company.Id() && entry.Entity == "FinancialPeriod" && entry.RecordId == id.ToString(CultureInfo.InvariantCulture));
        entries.Skip(1).ShouldAllBe(entry => entry.Module == "Administration" && entry.Section == "Basic" && entry.UserId == admin.UserId);

        string[] expected = ["Draft>Open", "Open>Closed", "Closed>Locked", "Locked>Open"];
        for (var index = 0; index < 4; index++)
        {
            var entry = entries[index + 1];
            $"{entry.Old!.Value.Text("status")}>{entry.New!.Value.Text("status")}".ShouldBe(expected[index]);
            entry.Old!.Value.PropertyNames().ShouldBe(["status"]);
            entry.Metadata!.Value.GetProperty("financialYearId").GetInt64().ShouldBe(year.Id());
        }

        entries[1].Description.ShouldBe("Opened Financial Period 'Quarter 3 2026'");
        entries[4].Description.ShouldBe("Reopened Financial Period 'Quarter 3 2026'");
        entries[4].Metadata!.Value.Text("reason").ShouldBe("A restatement of the third quarter");
        entries[1].Metadata!.Value.TryGetProperty("reason", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task A_refused_action_leaves_nothing_in_the_log_and_changes_nothing()
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var id = year.PeriodIds()[0];
        using var closeDraft = await admin.PostAsync($"{PeriodUrl(id)}/close", company: company.Id());
        using var reopenDraft = await admin.PostAsync($"{PeriodUrl(id)}/reopen", new { reason = "Because" }, company.Id());
        closeDraft.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        reopenDraft.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await platform.FlushOutboxesAsync();

        (await AdminLog.OfPeriodAsync(id)).Select(entry => entry.Type).ShouldBe(["Create"]);
    }

    // --- the year's periods listed beside it ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_a_period_does_shows_in_its_years_detail_and_in_the_list_of_periods()
    {
        var (admin, company) = await WorkingAsync();
        var year = await OpenYearAsync(admin, company.Id());
        var id = year.PeriodIds()[0];
        await admin.DoAsync(PeriodUrl(id), "open", company.Id());

        (await admin.GetYearAsync(company.Id(), year.Id())).PeriodStatuses().ShouldBe(["Open", "Draft", "Draft", "Draft"]);

        using var list = await admin.GetAsync($"{Periods}?financialYearId={year.Id()}&lifecycle=Open", company.Id());
        (await list.ReadJsonAsync()).GetProperty("items").EnumerateArray().Select(item => item.Id()).ShouldBe([id]);
    }
}
