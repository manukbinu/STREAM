using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The posting checks of requirement 6 against REAL financial periods: the periods are made, opened, closed, locked and reopened through the Administration API, and a sample
/// table of the kind a business module will have (see <see cref="PostingDbContext"/>) is written to through the platform's save interceptor, which reads each period with a
/// lock inside the writing transaction. A write in a Draft, Closed or Locked period is refused with the right code, a close waits for a write that is under way, and a write
/// that arrives while a close is under way waits and is then refused.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FinancialPeriodsPostingGuardTests(PlatformFixture platform) : IAsyncLifetime
{
    private ServiceProvider _posting = null!;

    public async ValueTask InitializeAsync()
    {
        await PostingKit.CreateTableAsync();
        _posting = PostingKit.Build();
    }

    public async ValueTask DisposeAsync() => await _posting.DisposeAsync();

    private async Task<(AdminPerson Admin, JsonElement Company, JsonElement Year)> WorldAsync()
    {
        var (admin, company) = await FinancialKit.WorkingAsync(platform);
        return (admin, company, await admin.MakeYearAsync(company.Id(), 2026));
    }

    /// <summary>The periods of December: Draft, Open, Closed and Locked, made by the API as a person would.</summary>
    private static async Task<long> OpenPeriodAsync(AdminPerson admin, long companyId, JsonElement year, int index)
    {
        await admin.OpenEverythingAsync(companyId, year);
        return year.PeriodIds()[index];
    }

    private async Task PostAsync(long companyId, long periodId, DateOnly date, decimal amount = 10m)
    {
        await using var scope = _posting.Working(companyId, periodId);
        var db = scope.Db();
        db.Postings.Add(new Posting { PostedOn = date, Amount = amount });
        await db.SaveChangesAsync(Ct);
    }

    private static DateOnly Day(int month, int day) => new(2026, month, day);

    private async Task<PeriodViolationException> RefusedAsync(long companyId, long periodId, DateOnly date) =>
        await Should.ThrowAsync<PeriodViolationException>(() => PostAsync(companyId, periodId, date));

    private static async Task<long> PostingsInAsync(long periodId) =>
        long.Parse((await AdminDb.RowsAsync("SELECT count(*) FROM posting_test.postings WHERE financial_period_id = @period", ("period", periodId)))[0][0], CultureInfo.InvariantCulture);

    // ---- what the status of a real period allows ----------------------------------------------------------------------------------

    [Fact]
    public async Task A_transaction_is_posted_in_an_open_period_and_is_stamped_with_the_company_and_the_period_it_was_posted_to()
    {
        var (admin, company, year) = await WorldAsync();
        var june = await OpenPeriodAsync(admin, company.Id(), year, 5);

        await using var scope = _posting.Working(company.Id(), june);
        var posting = new Posting { PostedOn = Day(6, 15), Amount = 99m };
        scope.Db().Postings.Add(posting);
        await scope.Db().SaveChangesAsync(Ct);

        posting.CompanyId.ShouldBe(company.Id());
        posting.FinancialPeriodId.ShouldBe(june);
        (await PostingsInAsync(june)).ShouldBe(1);
    }

    [Fact]
    public async Task A_transaction_is_refused_in_a_draft_period_whose_year_is_open_and_nothing_is_written()
    {
        var (admin, company, year) = await WorldAsync();
        await admin.DoAsync(YearUrl(year.Id()), "open", company.Id());
        var draft = year.PeriodIds()[5];

        var refused = await RefusedAsync(company.Id(), draft, Day(6, 15));

        refused.Code.ShouldBe("period.not_open");
        refused.Message.ShouldBe("June 2026 is not open. Transactions cannot be created or changed in a period that is not open.");
        (await PostingsInAsync(draft)).ShouldBe(0);
    }

    [Fact]
    public async Task A_transaction_is_refused_in_a_closed_period_and_in_a_locked_one_each_with_its_own_code_and_words()
    {
        var (admin, company, year) = await WorldAsync();
        var closed = await OpenPeriodAsync(admin, company.Id(), year, 4);
        var locked = year.PeriodIds()[3];
        await admin.DoAsync(PeriodUrl(closed), "close", company.Id());
        await admin.DoAsync(PeriodUrl(locked), "close", company.Id());
        await admin.DoAsync(PeriodUrl(locked), "lock", company.Id());

        var inClosed = await RefusedAsync(company.Id(), closed, Day(5, 10));
        var inLocked = await RefusedAsync(company.Id(), locked, Day(4, 10));

        inClosed.Code.ShouldBe("period.closed");
        inClosed.Message.ShouldBe("May 2026 is closed. Transactions cannot be created or changed in a closed period.");
        inLocked.Code.ShouldBe("period.locked");
        inLocked.Message.ShouldBe("April 2026 is locked. Transactions cannot be created or changed in a locked period.");
        (await PostingsInAsync(closed)).ShouldBe(0);
        (await PostingsInAsync(locked)).ShouldBe(0);
    }

    [Fact]
    public async Task A_period_that_is_switched_off_accepts_nothing_even_if_it_is_closed_and_one_that_is_switched_on_again_is_judged_by_its_status_again()
    {
        var (admin, company, year) = await WorldAsync();
        var may = await OpenPeriodAsync(admin, company.Id(), year, 4);
        await admin.DoAsync(PeriodUrl(may), "close", company.Id());
        await admin.DoAsync(PeriodUrl(may), "deactivate", company.Id());

        (await RefusedAsync(company.Id(), may, Day(5, 10))).Code.ShouldBe("period.not_open");

        await admin.DoAsync(PeriodUrl(may), "activate", company.Id());
        (await RefusedAsync(company.Id(), may, Day(5, 10))).Code.ShouldBe("period.closed");
    }

    [Fact]
    public async Task A_transaction_whose_date_is_outside_the_period_is_refused_on_the_date_field_with_the_dates_of_the_period_in_the_message()
    {
        var (admin, company, year) = await WorldAsync();
        var june = await OpenPeriodAsync(admin, company.Id(), year, 5);

        foreach (var date in new[] { Day(5, 31), Day(7, 1) })
        {
            var refused = await RefusedAsync(company.Id(), june, date);

            refused.Code.ShouldBe("period.date_out_of_range");
            refused.Error.FieldErrors!.ShouldContainKey("transactionDate");
            refused.Message.ShouldContain("1 June 2026 to 30 June 2026");
        }

        await PostAsync(company.Id(), june, Day(6, 1));
        await PostAsync(company.Id(), june, Day(6, 30));
        (await PostingsInAsync(june)).ShouldBe(2, "both end days are inside the period");
    }

    [Fact]
    public async Task A_period_of_another_company_or_one_that_does_not_exist_is_not_available_to_this_one()
    {
        var (admin, company, year) = await WorldAsync();
        var other = await admin.MakeCompanyAsync();
        admin.UseCompany(other.Id());
        var foreignYear = await admin.MakeYearAsync(other.Id(), 2026);
        var foreign = await OpenPeriodAsync(admin, other.Id(), foreignYear, 5);
        _ = year;

        (await RefusedAsync(company.Id(), foreign, Day(6, 15))).Code.ShouldBe("context.period_unavailable");
        (await RefusedAsync(company.Id(), 999_999_999, Day(6, 15))).Code.ShouldBe("context.period_unavailable");
    }

    [Fact]
    public async Task A_closed_period_that_is_reopened_accepts_transactions_again_and_one_that_is_closed_again_refuses_them()
    {
        var (admin, company, year) = await WorldAsync();
        var june = await OpenPeriodAsync(admin, company.Id(), year, 5);
        await admin.DoAsync(PeriodUrl(june), "close", company.Id());
        (await RefusedAsync(company.Id(), june, Day(6, 15))).Code.ShouldBe("period.closed");

        await admin.DoAsync(PeriodUrl(june), "reopen", company.Id(), new { reason = "A late invoice" });
        await PostAsync(company.Id(), june, Day(6, 15));

        await admin.DoAsync(PeriodUrl(june), "close", company.Id());
        (await RefusedAsync(company.Id(), june, Day(6, 16))).Code.ShouldBe("period.closed");
        (await PostingsInAsync(june)).ShouldBe(1);
    }

    [Fact]
    public async Task What_was_posted_before_a_period_closed_cannot_be_changed_or_deleted_afterwards()
    {
        var (admin, company, year) = await WorldAsync();
        var june = await OpenPeriodAsync(admin, company.Id(), year, 5);
        await PostAsync(company.Id(), june, Day(6, 15), 100m);
        await admin.DoAsync(PeriodUrl(june), "close", company.Id());

        await using (var change = _posting.Working(company.Id(), june))
        {
            var posting = await change.Db().Postings.SingleAsync(candidate => candidate.FinancialPeriodId == june, Ct);
            posting.Amount = 5m;
            (await Should.ThrowAsync<PeriodViolationException>(() => change.Db().SaveChangesAsync(Ct))).Code.ShouldBe("period.closed");
        }

        await using (var delete = _posting.Working(company.Id(), june))
        {
            delete.Db().Postings.Remove(await delete.Db().Postings.SingleAsync(candidate => candidate.FinancialPeriodId == june, Ct));
            (await Should.ThrowAsync<PeriodViolationException>(() => delete.Db().SaveChangesAsync(Ct))).Code.ShouldBe("period.closed");
        }

        (await AdminDb.RowsAsync("SELECT amount::text, is_deleted FROM posting_test.postings WHERE financial_period_id = @period", ("period", june)))[0].ShouldBe(["100", "False"]);
    }

    // ---- a close and a write that overlap ------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_close_waits_for_a_write_that_is_under_way_and_once_it_has_committed_nothing_more_can_be_written()
    {
        var (admin, company, year) = await WorldAsync();
        var june = await OpenPeriodAsync(admin, company.Id(), year, 5);

        // A write is under way: it has passed the guard (and holds its share of the period) and has not committed.
        await using var writing = _posting.Working(company.Id(), june);
        await using var transaction = await writing.Db().Database.BeginTransactionAsync(Ct);
        writing.Db().Postings.Add(new Posting { PostedOn = Day(6, 15), Amount = 10m });
        await writing.Db().SaveChangesAsync(Ct);

        var close = admin.PostAsync($"{PeriodUrl(june)}/close", company: company.Id());
        await AdminDb.WaitUntilARequestIsBlockedAsync();
        close.IsCompleted.ShouldBeFalse("the close has to wait for the write that is under way");
        (await AdminDb.RowsAsync("SELECT status FROM administration.financial_periods WHERE id = @id", ("id", june)))[0][0].ShouldBe("Open");

        await transaction.CommitAsync(Ct);

        using var closed = await close;
        closed.StatusCode.ShouldBe(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync(Ct));
        (await PostingsInAsync(june)).ShouldBe(1, "the write that was under way is in");
        (await RefusedAsync(company.Id(), june, Day(6, 16))).Code.ShouldBe("period.closed");
        (await PostingsInAsync(june)).ShouldBe(1, "and nothing was written after the close");
    }

    [Fact]
    public async Task A_write_that_arrives_while_a_close_is_under_way_waits_for_it_and_is_then_refused()
    {
        var (admin, company, year) = await WorldAsync();
        var june = await OpenPeriodAsync(admin, company.Id(), year, 5);

        // The close is under way: it has changed the status and has not committed.
        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                await AdminDb.ExecuteAsync(connection, transaction, "UPDATE administration.financial_periods SET status = 'Closed' WHERE id = @id", ("id", june));

                var write = RefusedAsync(company.Id(), june, Day(6, 15));
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                write.IsCompleted.ShouldBeFalse("the write has to wait for the close");
                await transaction.CommitAsync(Ct);

                (await write).Code.ShouldBe("period.closed", "it read the period after the close, and found it closed");
            }
        }

        (await PostingsInAsync(june)).ShouldBe(0);
    }

    [Fact]
    public async Task A_write_that_is_rolled_back_gives_the_period_up_and_the_close_goes_ahead()
    {
        var (admin, company, year) = await WorldAsync();
        var june = await OpenPeriodAsync(admin, company.Id(), year, 5);

        await using var writing = _posting.Working(company.Id(), june);
        await using var transaction = await writing.Db().Database.BeginTransactionAsync(Ct);
        writing.Db().Postings.Add(new Posting { PostedOn = Day(6, 15), Amount = 10m });
        await writing.Db().SaveChangesAsync(Ct);

        var close = admin.PostAsync($"{PeriodUrl(june)}/close", company: company.Id());
        await AdminDb.WaitUntilARequestIsBlockedAsync();
        await transaction.RollbackAsync(Ct);

        using var closed = await close;
        closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await PostingsInAsync(june)).ShouldBe(0);
    }

    [Fact]
    public async Task Two_writes_to_the_same_period_do_not_wait_for_each_other()
    {
        var (admin, company, year) = await WorldAsync();
        var june = await OpenPeriodAsync(admin, company.Id(), year, 5);

        await using var first = _posting.Working(company.Id(), june);
        await using var transaction = await first.Db().Database.BeginTransactionAsync(Ct);
        first.Db().Postings.Add(new Posting { PostedOn = Day(6, 1), Amount = 1m });
        await first.Db().SaveChangesAsync(Ct);

        // The second goes through while the first is still open: a period is held in share mode by every write, which shares.
        await PostAsync(company.Id(), june, Day(6, 2));
        await transaction.CommitAsync(Ct);

        (await PostingsInAsync(june)).ShouldBe(2);
    }

    // ---- the early check the commands use, against the real table --------------------------------------------------------------------

    [Fact]
    public async Task The_lookup_the_command_pipeline_uses_reads_the_real_period_with_its_dates_and_status()
    {
        var (admin, company, year) = await WorldAsync();
        var june = await OpenPeriodAsync(admin, company.Id(), year, 5);
        await admin.DoAsync(PeriodUrl(june), "close", company.Id());

        await using var scope = platform.Administration.Services.CreateAsyncScope();
        var lookup = scope.ServiceProvider.GetRequiredService<IFinancialPeriodLookup>();

        var info = (await lookup.FindAsync(june, Ct)).ShouldNotBeNull();

        info.CompanyId.ShouldBe(company.Id());
        info.Name.ShouldBe("June 2026");
        info.StartDate.ShouldBe(Day(6, 1));
        info.EndDate.ShouldBe(Day(6, 30));
        info.Status.ShouldBe(FinancialPeriodStatus.Closed);
        info.IsActive.ShouldBeTrue();
        PeriodRules.CheckStatus(info, company.Id())!.Code.ShouldBe("period.closed");

        (await lookup.FindAsync(999_999_999, Ct)).ShouldBeNull();
        _ = year;
    }

    [Fact]
    public async Task A_deleted_period_is_not_found_by_the_lookup()
    {
        var (admin, company) = await FinancialKit.WorkingAsync(platform);
        var year = await admin.MakeYearAsync(company.Id(), 2026, "quarterly");
        var first = year.PeriodIds()[0];
        (await admin.DeleteAsync(PeriodUrl(first), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using var scope = platform.Administration.Services.CreateAsyncScope();

        (await scope.ServiceProvider.GetRequiredService<IFinancialPeriodLookup>().FindAsync(first, Ct)).ShouldBeNull();
    }
}
