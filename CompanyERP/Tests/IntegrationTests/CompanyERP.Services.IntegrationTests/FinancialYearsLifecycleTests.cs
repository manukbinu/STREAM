using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The life cycle of a financial year over HTTP: Draft, Open, Closed, Locked and the way back, each step with its own permission, the rules between a year and its periods, the
/// reason a reopening needs, and every action written to the activity log by the year itself (and, for a lock, by each period it locks), with the old and the new status.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FinancialYearsLifecycleTests(PlatformFixture platform)
{
    private async Task<(AdminPerson Admin, JsonElement Company)> WorkingAsync() => await FinancialKit.WorkingAsync(platform);

    private static string StatusOf(JsonElement record) => record.Text("status")!;

    /// <summary>A year of 2026 with every period closed and the year closed.</summary>
    private static async Task<JsonElement> ClosedYearAsync(AdminPerson admin, long companyId, int calendarYear = 2026, string pattern = "monthly")
    {
        var year = await admin.MakeYearAsync(companyId, calendarYear, pattern);
        await admin.CloseAllPeriodsAsync(companyId, year);
        return await admin.DoAsync(YearUrl(year.Id()), "close", companyId);
    }

    private static async Task<JsonElement> LockedYearAsync(AdminPerson admin, long companyId, int calendarYear = 2026, string pattern = "monthly")
    {
        var year = await ClosedYearAsync(admin, companyId, calendarYear, pattern);
        return await admin.DoAsync(YearUrl(year.Id()), "lock", companyId);
    }

    // --- opening ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_year_whose_periods_cover_it_is_opened_and_the_answer_says_who_and_when_and_its_periods_stay_drafts()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id());

        var before = TimeProvider.System.GetUtcNow();
        using var response = await admin.PostAsync($"{YearUrl(made.Id())}/open", company: company.Id());

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var opened = await response.ReadJsonAsync();
        StatusOf(opened).ShouldBe("Open");
        opened.Text("statusChangedByName").ShouldBe($"Test {admin.Username}");
        DateTimeOffset.Parse(opened.Text("statusChangedAt")!, CultureInfo.InvariantCulture).ShouldBeInRange(before.AddSeconds(-2), TimeProvider.System.GetUtcNow().AddSeconds(2));
        opened.Version().ShouldNotBe(made.Version());
        opened.PeriodStatuses().ShouldAllBe(status => status == "Draft", "opening a year opens none of its periods");

        (await AdminDb.RowsAsync("SELECT status_changed_by FROM administration.financial_years WHERE id = @id", ("id", made.Id())))[0][0].ShouldBe(admin.UserId.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_year_with_no_periods_cannot_be_opened_and_the_message_says_what_to_add()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "none");

        using var response = await admin.PostAsync($"{YearUrl(made.Id())}/open", company: company.Id());

        var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.year_has_gap");
        problem.Text("detail")!.ShouldContain("has no periods");
        problem.Text("detail")!.ShouldContain("1 January 2026 to 31 December 2026");
        StatusOf(await admin.GetYearAsync(company.Id(), made.Id())).ShouldBe("Draft");
    }

    [Fact]
    public async Task A_year_whose_periods_leave_a_gap_cannot_be_opened_until_the_gap_is_filled()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id());
        (await admin.DeleteAsync(PeriodUrl(made.PeriodIds()[5]), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var refused = await admin.PostAsync($"{YearUrl(made.Id())}/open", company: company.Id());
        (await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.year_has_gap")).Text("detail")!.ShouldContain("No period covers 1 June 2026 to 30 June 2026.");

        await admin.MakePeriodAsync(company.Id(), made.Id(), 6, "2026-06-01", "2026-06-30", code: AdminNames.Code("JUN"));

        StatusOf(await admin.DoAsync(YearUrl(made.Id()), "open", company.Id())).ShouldBe("Open");
    }

    [Fact]
    public async Task Opening_a_year_that_is_not_a_draft_says_that_somebody_changed_it_and_is_a_conflict_the_application_already_knows()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id());
        await admin.DoAsync(YearUrl(made.Id()), "open", company.Id());

        using var again = await admin.PostAsync($"{YearUrl(made.Id())}/open", company: company.Id());

        var problem = await again.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        problem.Text("detail")!.ShouldContain("is open, so it cannot be opened");
    }

    // --- closing --------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_year_cannot_be_closed_while_a_period_is_not_closed_or_locked_and_is_closed_once_every_one_is()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id());
        await admin.OpenEverythingAsync(company.Id(), made);
        var ids = made.PeriodIds();
        foreach (var id in ids.Take(11))
        {
            await admin.DoAsync(PeriodUrl(id), "close", company.Id());
        }

        using var refused = await admin.PostAsync($"{YearUrl(made.Id())}/close", company: company.Id());
        var problem = await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.periods_not_closed");
        problem.Text("detail")!.ShouldBe($"Financial year '{made.Text("name")}' cannot be closed while period 'December 2026' is open. Close or lock every period first.");
        StatusOf(await admin.GetYearAsync(company.Id(), made.Id())).ShouldBe("Open");

        await admin.DoAsync(PeriodUrl(ids[11]), "close", company.Id());
        var closed = await admin.DoAsync(YearUrl(made.Id()), "close", company.Id());
        StatusOf(closed).ShouldBe("Closed");
        closed.PeriodStatuses().ShouldAllBe(status => status == "Closed");
    }

    [Fact]
    public async Task A_period_that_is_still_a_draft_in_an_open_year_stops_it_from_closing()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.DoAsync(YearUrl(made.Id()), "open", company.Id());
        foreach (var id in made.PeriodIds().Take(3))
        {
            await admin.DoAsync(PeriodUrl(id), "open", company.Id());
            await admin.DoAsync(PeriodUrl(id), "close", company.Id());
        }

        using var refused = await admin.PostAsync($"{YearUrl(made.Id())}/close", company: company.Id());

        (await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.periods_not_closed")).Text("detail")!.ShouldContain("is draft");
    }

    // --- locking --------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Locking_a_closed_year_locks_every_one_of_its_periods_in_the_same_save()
    {
        var (admin, company) = await WorkingAsync();
        var closed = await ClosedYearAsync(admin, company.Id());

        var locked = await admin.DoAsync(YearUrl(closed.Id()), "lock", company.Id());

        StatusOf(locked).ShouldBe("Locked");
        locked.PeriodStatuses().ShouldAllBe(status => status == "Locked");
        locked.GetProperty("periods").EnumerateArray().ShouldAllBe(period => period.Text("statusChangedByName") == $"Test {admin.Username}");
        (await AdminDb.RowsAsync("SELECT count(DISTINCT modified_at) FROM administration.financial_periods WHERE financial_year_id = @id", ("id", closed.Id())))[0][0].ShouldBe("1", "one save");
    }

    [Fact]
    public async Task A_period_that_was_locked_on_its_own_keeps_its_own_lock_when_the_year_is_locked()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.CloseAllPeriodsAsync(company.Id(), made);
        var first = made.PeriodIds()[0];
        var lockedAlone = await admin.DoAsync(PeriodUrl(first), "lock", company.Id());
        await admin.DoAsync(YearUrl(made.Id()), "close", company.Id());

        var locked = await admin.DoAsync(YearUrl(made.Id()), "lock", company.Id());

        locked.GetProperty("periods")[0].Version().ShouldBe(lockedAlone.Version(), "it was not written again");
        locked.PeriodStatuses().ShouldAllBe(status => status == "Locked");
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("open")]
    [InlineData("locked")]
    public async Task Only_a_closed_year_can_be_locked_and_only_an_open_one_closed(string state)
    {
        var (admin, company) = await WorkingAsync();
        var year = state switch
        {
            "draft" => await admin.MakeYearAsync(company.Id()),
            "open" => await OpenedYearAsync(admin, company.Id()),
            _ => await LockedYearAsync(admin, company.Id()),
        };

        using var lockIt = await admin.PostAsync($"{YearUrl(year.Id())}/lock", company: company.Id());
        await lockIt.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");

        if (state != "open")
        {
            using var closeIt = await admin.PostAsync($"{YearUrl(year.Id())}/close", company: company.Id());
            await closeIt.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        }
    }

    private static async Task<JsonElement> OpenedYearAsync(AdminPerson admin, long companyId)
    {
        var year = await admin.MakeYearAsync(companyId);
        await admin.OpenEverythingAsync(companyId, year);
        return await admin.GetYearAsync(companyId, year.Id());
    }

    // --- reopening -------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_closed_year_is_reopened_for_a_reason_by_someone_who_may_reopen_and_none_of_its_periods_is_reopened()
    {
        var (admin, company) = await WorkingAsync();
        var closed = await ClosedYearAsync(admin, company.Id());

        var reopened = await admin.DoAsync(YearUrl(closed.Id()), "reopen", company.Id(), new { reason = "The auditors asked for a correction" });

        StatusOf(reopened).ShouldBe("Open");
        reopened.PeriodStatuses().ShouldAllBe(status => status == "Closed", "reopening a year reopens no period");
    }

    [Fact]
    public async Task A_locked_year_is_reopened_by_someone_who_may_reopen_locked_ones_and_its_periods_stay_locked()
    {
        var (admin, company) = await WorkingAsync();
        var locked = await LockedYearAsync(admin, company.Id());

        var reopened = await admin.DoAsync(YearUrl(locked.Id()), "reopen", company.Id(), new { reason = "A restatement" });

        StatusOf(reopened).ShouldBe("Open");
        reopened.PeriodStatuses().ShouldAllBe(status => status == "Locked");
    }

    [Fact]
    public async Task Which_permission_a_reopening_needs_depends_on_the_status_of_the_year_and_each_is_enough_for_its_own()
    {
        var (admin, company) = await WorkingAsync();
        var closed = await ClosedYearAsync(admin, company.Id(), 2026);
        var locked = await LockedYearAsync(admin, company.Id(), 2027);

        var onlyReopen = await AdminPerson.CreateAsync(platform, YearPermission("view"), YearPermission("reopen"));
        onlyReopen.UseCompany(company.Id());
        var onlyReopenLocked = await AdminPerson.CreateAsync(platform, YearPermission("view"), YearPermission("reopen-locked"));
        onlyReopenLocked.UseCompany(company.Id());

        // Reopen alone: not for a locked year.
        using var lockedByReopen = await onlyReopen.PostAsync($"{YearUrl(locked.Id())}/reopen", new { reason = "Because" }, company.Id());
        var refusedLocked = await lockedByReopen.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        refusedLocked.Text("detail")!.ShouldBe("You may not reopen a locked financial year.");

        // Reopen locked alone: not for a closed year.
        using var closedByLocked = await onlyReopenLocked.PostAsync($"{YearUrl(closed.Id())}/reopen", new { reason = "Because" }, company.Id());
        (await closedByLocked.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied")).Text("detail")!.ShouldBe("You may not reopen a closed financial year.");

        StatusOf(await admin.GetYearAsync(company.Id(), closed.Id())).ShouldBe("Closed");
        StatusOf(await admin.GetYearAsync(company.Id(), locked.Id())).ShouldBe("Locked");

        // Each for its own.
        StatusOf(await onlyReopen.DoAsync(YearUrl(closed.Id()), "reopen", company.Id(), new { reason = "Because" })).ShouldBe("Open");
        StatusOf(await onlyReopenLocked.DoAsync(YearUrl(locked.Id()), "reopen", company.Id(), new { reason = "Because" })).ShouldBe("Open");
    }

    [Fact]
    public async Task Somebody_who_holds_neither_reopening_permission_is_refused_before_anything_is_read_so_the_answer_tells_them_nothing_about_the_year()
    {
        var (admin, company) = await WorkingAsync();
        var closed = await ClosedYearAsync(admin, company.Id());
        var person = await AdminPerson.CreateAsync(platform, [.. YearPermissions.Where(code => !code.EndsWith("reopen", StringComparison.Ordinal) && !code.EndsWith("reopen-locked", StringComparison.Ordinal))]);
        person.UseCompany(company.Id());

        using var existing = await person.PostAsync($"{YearUrl(closed.Id())}/reopen", new { reason = "Because" }, company.Id());
        using var missing = await person.PostAsync($"{YearUrl(999_999_999)}/reopen", new { reason = "Because" }, company.Id());

        var first = await existing.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        var second = await missing.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        first.Text("detail").ShouldBe(second.Text("detail"));
        StatusOf(await admin.GetYearAsync(company.Id(), closed.Id())).ShouldBe("Closed");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Reopening_needs_a_reason_and_the_refusal_is_a_400_on_the_reason_field_for_a_closed_year_and_a_locked_one(string? reason)
    {
        var (admin, company) = await WorkingAsync();
        var closed = await ClosedYearAsync(admin, company.Id(), 2026);
        var locked = await LockedYearAsync(admin, company.Id(), 2027);

        foreach (var year in new[] { closed, locked })
        {
            using var response = await admin.PostAsync($"{YearUrl(year.Id())}/reopen", reason is null ? new { } : new { reason }, company.Id());

            var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "financial.reason_required");
            problem.FieldErrors("reason").ShouldBe(["Give the reason for reopening."]);
        }

        StatusOf(await admin.GetYearAsync(company.Id(), closed.Id())).ShouldBe("Closed");
        StatusOf(await admin.GetYearAsync(company.Id(), locked.Id())).ShouldBe("Locked");
    }

    [Fact]
    public async Task A_reopening_with_no_body_at_all_is_a_missing_reason_and_a_reason_too_long_to_keep_is_a_validation_error()
    {
        var (admin, company) = await WorkingAsync();
        var closed = await ClosedYearAsync(admin, company.Id());

        using var noBody = await admin.PostAsync($"{YearUrl(closed.Id())}/reopen", company: company.Id());
        await noBody.ProblemAsync(HttpStatusCode.BadRequest, "financial.reason_required");

        using var tooLong = await admin.PostAsync($"{YearUrl(closed.Id())}/reopen", new { reason = new string('r', 501) }, company.Id());
        (await tooLong.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("reason").ShouldBe(["The reason can have at most 500 characters."]);

        using var longest = await admin.PostAsync($"{YearUrl(closed.Id())}/reopen", new { reason = new string('r', 500) }, company.Id());
        longest.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("open")]
    public async Task A_year_that_is_neither_closed_nor_locked_cannot_be_reopened(string state)
    {
        var (admin, company) = await WorkingAsync();
        var year = state == "draft" ? await admin.MakeYearAsync(company.Id()) : await OpenedYearAsync(admin, company.Id());

        using var response = await admin.PostAsync($"{YearUrl(year.Id())}/reopen", new { reason = "Because" }, company.Id());

        await response.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
    }

    [Fact]
    public async Task A_reopened_year_can_be_closed_again_once_its_periods_allow_and_the_whole_way_round_is_possible_twice()
    {
        var (admin, company) = await WorkingAsync();
        var closed = await ClosedYearAsync(admin, company.Id());

        await admin.DoAsync(YearUrl(closed.Id()), "reopen", company.Id(), new { reason = "First" });
        await admin.DoAsync(YearUrl(closed.Id()), "close", company.Id());
        await admin.DoAsync(YearUrl(closed.Id()), "lock", company.Id());
        await admin.DoAsync(YearUrl(closed.Id()), "reopen", company.Id(), new { reason = "Second" });
        StatusOf(await admin.DoAsync(YearUrl(closed.Id()), "close", company.Id())).ShouldBe("Closed");
    }

    // --- the activity log -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_action_of_the_life_cycle_is_one_named_entry_of_the_year_with_the_old_and_new_status_and_nothing_else_is_written_for_the_status()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.CloseAllPeriodsAsync(company.Id(), made);
        await admin.DoAsync(YearUrl(made.Id()), "close", company.Id());
        await admin.DoAsync(YearUrl(made.Id()), "lock", company.Id());
        await admin.DoAsync(YearUrl(made.Id()), "reopen", company.Id(), new { reason = "A restatement" });
        await platform.FlushOutboxesAsync();

        var entries = await AdminLog.OfRecordAsync("FinancialYear", made.Id());

        entries.Select(entry => entry.Type).ShouldBe(["Create", "OpenFinancialYear", "CloseFinancialYear", "LockFinancialYear", "ReopenFinancialYear"], "one action, one entry: no Update beside any of them");
        entries.Skip(1).ShouldAllBe(entry => entry.Module == "Administration" && entry.Section == "Basic" && entry.UserId == admin.UserId && entry.CompanyId == company.Id() && entry.Entity == "FinancialYear");
        entries.Skip(1).ShouldAllBe(entry => entry.FinancialPeriodId == null, "an entry about a year is not about a period");

        string[] expected = ["Draft>Open", "Open>Closed", "Closed>Locked", "Locked>Open"];
        for (var index = 0; index < 4; index++)
        {
            var entry = entries[index + 1];
            $"{entry.Old!.Value.Text("status")}>{entry.New!.Value.Text("status")}".ShouldBe(expected[index]);
            entry.Old!.Value.PropertyNames().ShouldBe(["status"]);
        }

        entries[1].Description.ShouldBe($"Opened Financial Year '{made.Text("name")}'");
        entries[4].Description.ShouldBe($"Reopened Financial Year '{made.Text("name")}'");
        entries[4].Metadata!.Value.Text("reason").ShouldBe("A restatement", "a reopening carries its reason");
        entries[4].Metadata!.Value.Text("label").ShouldBe(made.Text("name"));
        entries[1].Metadata!.Value.TryGetProperty("reason", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Locking_a_year_writes_an_entry_for_the_year_and_one_for_each_period_it_locks_each_about_that_period()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.CloseAllPeriodsAsync(company.Id(), made);
        await admin.DoAsync(YearUrl(made.Id()), "close", company.Id());
        await admin.DoAsync(YearUrl(made.Id()), "lock", company.Id());
        await platform.FlushOutboxesAsync();

        foreach (var periodId in made.PeriodIds())
        {
            var entries = await AdminLog.OfPeriodAsync(periodId);

            entries.Select(entry => entry.Type).ShouldBe(["Create", "OpenFinancialPeriod", "CloseFinancialPeriod", "LockFinancialPeriod"]);
            var locked = entries[^1];
            locked.FinancialPeriodId.ShouldBe(periodId);
            locked.CompanyId.ShouldBe(company.Id());
            locked.Old!.Value.Text("status").ShouldBe("Closed");
            locked.New!.Value.Text("status").ShouldBe("Locked");
            locked.Metadata!.Value.GetProperty("financialYearId").GetInt64().ShouldBe(made.Id(), "the entry says which year it is in");
        }

        (await AdminLog.OfRecordAsync("FinancialYear", made.Id())).Select(entry => entry.Type).ShouldContain("LockFinancialYear");
    }

    [Fact]
    public async Task A_refused_action_leaves_nothing_in_the_log_and_changes_nothing()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id());
        using var refusedClose = await admin.PostAsync($"{YearUrl(made.Id())}/close", company: company.Id());
        using var refusedReopen = await admin.PostAsync($"{YearUrl(made.Id())}/reopen", new { reason = "Because" }, company.Id());
        refusedClose.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        refusedReopen.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await platform.FlushOutboxesAsync();

        (await AdminLog.OfRecordAsync("FinancialYear", made.Id())).Select(entry => entry.Type).ShouldBe(["Create"]);
        (await admin.GetYearAsync(company.Id(), made.Id())).Version().ShouldBe(made.Version());
    }

    // --- the year is locked while it is judged ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_year_cannot_be_closed_beneath_a_period_that_is_being_reopened_at_the_same_moment()
    {
        var (admin, company) = await WorkingAsync();
        var made = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        await admin.CloseAllPeriodsAsync(company.Id(), made);
        var firstPeriod = made.PeriodIds()[0];

        // Another request is in the middle of reopening the first period: it has read its year (holding it, as a period does while it is judged) and has changed the period, and has not committed.
        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                await AdminDb.ExecuteAsync(connection, transaction, "SELECT id FROM administration.financial_years WHERE id = @id FOR SHARE", ("id", made.Id()));
                await AdminDb.ExecuteAsync(connection, transaction, "UPDATE administration.financial_periods SET status = 'Open' WHERE id = @id", ("id", firstPeriod));

                var close = admin.PostAsync($"{YearUrl(made.Id())}/close", company: company.Id());
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await close;
                var problem = await response.ProblemAsync(HttpStatusCode.UnprocessableEntity, "financial.periods_not_closed");
                problem.Text("detail")!.ShouldContain("is open", Shouldly.Case.Insensitive, "the year looked at its periods only after the other request was done, and saw the one it opened");
            }
        }

        StatusOf(await admin.GetYearAsync(company.Id(), made.Id())).ShouldBe("Open");
    }
}
