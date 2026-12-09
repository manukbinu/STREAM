using CompanyERP.Persistence.Tests.Support;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using CompanyERP.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CompanyERP.Persistence.Tests;

/// <summary>
/// The posting checks of a financial period, enforced by the data layer on every save whichever code wrote the row: the period must be open
/// (not a draft, not inactive, not closed, not locked), the transaction date must lie inside it, and a close of the period waits for the
/// writes that are already under way. Real PostgreSQL, the platform's interceptor, a test model with branches, periods and receipts.
/// </summary>
[Collection(PersistenceGroup.Name)]
public sealed class PeriodGuardTests(PersistenceFixture fixture) : IAsyncLifetime
{
    // Company 1 has branches 10 and 11 and these periods; company 2 has branch 20 and period 200.
    private const long Open = 100;
    private const long Closed = 101;
    private const long Locked = 102;
    private const long Draft = 103;
    private const long Inactive = 104;
    private const long OtherCompanysPeriod = 200;

    private static readonly DateOnly December15 = new(2026, 12, 15);

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync();

        await fixture.AddBranchesAsync((1, 10), (1, 11), (2, 20));
        await fixture.AddPeriodAsync(1, Open);
        await fixture.AddPeriodAsync(1, Closed, FinancialPeriodStatus.Closed, start: new DateOnly(2026, 11, 1), end: new DateOnly(2026, 11, 30));
        await fixture.AddPeriodAsync(1, Locked, FinancialPeriodStatus.Locked, start: new DateOnly(2026, 10, 1), end: new DateOnly(2026, 10, 31));
        await fixture.AddPeriodAsync(1, Draft, FinancialPeriodStatus.Draft, start: new DateOnly(2027, 1, 1), end: new DateOnly(2027, 1, 31));
        await fixture.AddPeriodAsync(1, Inactive, FinancialPeriodStatus.Open, active: false, start: new DateOnly(2027, 2, 1), end: new DateOnly(2027, 2, 28));
        await fixture.AddPeriodAsync(2, OtherCompanysPeriod);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private AsyncServiceScope Working(long? period = Open, long branch = 10) =>
        fixture.NewScope(org => org.SetScoped(1, branch, period, BranchAccess.All));

    private static async Task<long> PostAsync(AsyncServiceScope scope, DateOnly date, decimal amount = 100m)
    {
        var db = PersistenceFixture.Db(scope);
        var receipt = new Receipt { Date = date, Amount = amount };
        db.Receipts.Add(receipt);
        await db.SaveChangesAsync(Ct);
        return receipt.Id;
    }

    private static async Task<PeriodViolationException> RefusedAsync(Func<Task> save) => await Should.ThrowAsync<PeriodViolationException>(save);

    // ---- Stamping --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_transaction_is_stamped_with_the_selected_company_branch_and_period()
    {
        await using var scope = Working();
        var db = PersistenceFixture.Db(scope);
        var receipt = new Receipt { Date = December15, Amount = 25m };
        db.Receipts.Add(receipt);

        await db.SaveChangesAsync(Ct);

        receipt.CompanyId.ShouldBe(1);
        receipt.BranchId.ShouldBe(10);
        receipt.FinancialPeriodId.ShouldBe(Open);
    }

    [Fact]
    public async Task A_new_transaction_needs_a_selected_period_and_a_selected_branch()
    {
        await using (var noPeriod = Working(period: null))
        {
            var db = PersistenceFixture.Db(noPeriod);
            db.Receipts.Add(new Receipt { Date = December15 });
            var failure = await Should.ThrowAsync<OrgContextNotSetException>(() => db.SaveChangesAsync(Ct));
            failure.Message.ShouldContain("financial period");
        }

        await using var noBranch = fixture.NewScope(org => org.SetScoped(1, branchId: null, financialPeriodId: Open, branches: BranchAccess.All));
        var db2 = PersistenceFixture.Db(noBranch);
        db2.Receipts.Add(new Receipt { Date = December15 });
        var failure2 = await Should.ThrowAsync<OrgContextNotSetException>(() => db2.SaveChangesAsync(Ct));
        failure2.Message.ShouldContain("branch");
    }

    [Fact]
    public async Task A_transaction_naming_another_period_than_the_selected_one_is_refused()
    {
        await using var scope = Working();
        var db = PersistenceFixture.Db(scope);
        db.Receipts.Add(new Receipt { Date = December15 }.In(1, 10, Closed));

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_period_that_does_not_exist_or_belongs_to_another_company_is_unavailable()
    {
        await using (var missing = Working(period: 999))
        {
            var db = PersistenceFixture.Db(missing);
            db.Receipts.Add(new Receipt { Date = December15 });
            (await RefusedAsync(() => db.SaveChangesAsync(Ct))).Code.ShouldBe(ContextCodes.PeriodUnavailable);
        }

        await using var foreign = Working(period: OtherCompanysPeriod);
        var db2 = PersistenceFixture.Db(foreign);
        db2.Receipts.Add(new Receipt { Date = December15 });
        (await RefusedAsync(() => db2.SaveChangesAsync(Ct))).Code.ShouldBe(ContextCodes.PeriodUnavailable);
    }

    // ---- Status ----------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(Closed, PeriodCodes.Closed, "2026-11-15")]
    [InlineData(Locked, PeriodCodes.Locked, "2026-10-15")]
    [InlineData(Draft, PeriodCodes.NotOpen, "2027-01-15")]
    [InlineData(Inactive, PeriodCodes.NotOpen, "2027-02-15")]
    public async Task A_transaction_is_refused_in_a_period_that_is_not_open(long period, string code, string date)
    {
        await using var scope = Working(period);
        var db = PersistenceFixture.Db(scope);
        db.Receipts.Add(new Receipt { Date = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture) });

        var refused = await RefusedAsync(() => db.SaveChangesAsync(Ct));

        refused.Code.ShouldBe(code);
        refused.Message.ShouldContain($"Period {period}", Case.Sensitive, "the message names the period a person is looking at");

        await using var reader = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));
        (await PersistenceFixture.Db(reader).Receipts.CountAsync(Ct)).ShouldBe(0, "nothing was written");
    }

    // ---- The transaction date --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("2026-12-01", true)]
    [InlineData("2026-12-31", true)]
    [InlineData("2026-12-15", true)]
    [InlineData("2026-11-30", false)]
    [InlineData("2027-01-01", false)]
    public async Task The_transaction_date_must_lie_inside_the_period_and_both_end_dates_are_inside(string date, bool accepted)
    {
        await using var scope = Working();
        var db = PersistenceFixture.Db(scope);
        db.Receipts.Add(new Receipt { Date = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture) });

        if (accepted)
        {
            (await db.SaveChangesAsync(Ct)).ShouldBeGreaterThan(0);
            return;
        }

        var refused = await RefusedAsync(() => db.SaveChangesAsync(Ct));
        refused.Code.ShouldBe(PeriodCodes.DateOutOfRange);
        refused.Error.FieldErrors!.ShouldContainKey("transactionDate");
        refused.Message.ShouldContain("1 December 2026 to 31 December 2026", Case.Sensitive, "the message says what the dates of the period are");
    }

    [Fact]
    public async Task A_line_with_no_date_of_its_own_is_posted_on_the_date_of_its_receipt()
    {
        await using var scope = Working();
        var db = PersistenceFixture.Db(scope);
        var inside = new Receipt { Date = December15 };
        db.ReceiptLines.Add(new ReceiptLine { Receipt = inside, Item = "pen" });
        await db.SaveChangesAsync(Ct);

        var outside = new Receipt { Date = new DateOnly(2027, 3, 1) };
        db.ReceiptLines.Add(new ReceiptLine { Receipt = outside, Item = "pad" });

        (await RefusedAsync(() => db.SaveChangesAsync(Ct))).Code.ShouldBe(PeriodCodes.DateOutOfRange);
    }

    [Fact]
    public async Task A_line_loaded_without_its_receipt_still_answers_to_the_status_of_its_period()
    {
        long lineId;
        await using (var scope = Working())
        {
            var db = PersistenceFixture.Db(scope);
            var line = new ReceiptLine { Receipt = new Receipt { Date = December15 }, Item = "pen" };
            db.ReceiptLines.Add(line);
            await db.SaveChangesAsync(Ct);
            lineId = line.Id;
        }

        // The receipt is not loaded, so the date of the line is not known here: the period must still be open, and the receipt checks its own date.
        await using (var open = Working())
        {
            var db = PersistenceFixture.Db(open);
            (await db.ReceiptLines.SingleAsync(l => l.Id == lineId, Ct)).Item = "pencil";
            (await db.SaveChangesAsync(Ct)).ShouldBeGreaterThan(0);
        }

        await ClosePeriodAsync(Open);

        await using var closed = Working();
        var closedDb = PersistenceFixture.Db(closed);
        (await closedDb.ReceiptLines.SingleAsync(l => l.Id == lineId, Ct)).Item = "marker";
        (await RefusedAsync(() => closedDb.SaveChangesAsync(Ct))).Code.ShouldBe(PeriodCodes.Closed);
    }

    [Fact]
    public async Task A_record_with_a_period_but_no_branch_needs_no_branch()
    {
        await using var scope = fixture.NewScope(org => org.SetScoped(1, branchId: null, financialPeriodId: Open));
        var db = PersistenceFixture.Db(scope);
        var voucher = new Voucher { Date = December15 };
        db.Vouchers.Add(voucher);

        await db.SaveChangesAsync(Ct);

        voucher.FinancialPeriodId.ShouldBe(Open);
    }

    // ---- Changing and deleting what was posted ---------------------------------------------------------------------------

    [Fact]
    public async Task A_posted_transaction_can_be_changed_while_its_period_is_open()
    {
        long id;
        await using (var scope = Working())
        {
            id = await PostAsync(scope, December15);
        }

        await using var again = Working();
        var db = PersistenceFixture.Db(again);
        var receipt = await db.Receipts.SingleAsync(r => r.Id == id, Ct);
        receipt.Amount = 999m;

        (await db.SaveChangesAsync(Ct)).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task After_a_period_closes_nothing_on_a_posted_transaction_can_change_except_settlement_data()
    {
        long id;
        await using (var scope = Working())
        {
            id = await PostAsync(scope, December15);
        }

        await ClosePeriodAsync(Open);

        // Only the paid amount (marked as settlement data) moves: allowed, even though the period is closed.
        await using (var settle = Working())
        {
            var db = PersistenceFixture.Db(settle);
            var receipt = await db.Receipts.SingleAsync(r => r.Id == id, Ct);
            receipt.PaidAmount = 40m;
            (await db.SaveChangesAsync(Ct)).ShouldBeGreaterThan(0);
        }

        // Anything else is frozen with the period, alone or beside settlement data.
        await using (var edit = Working())
        {
            var db = PersistenceFixture.Db(edit);
            var receipt = await db.Receipts.SingleAsync(r => r.Id == id, Ct);
            receipt.Amount = 1m;
            (await RefusedAsync(() => db.SaveChangesAsync(Ct))).Code.ShouldBe(PeriodCodes.Closed);
        }

        await using (var both = Working())
        {
            var db = PersistenceFixture.Db(both);
            var receipt = await db.Receipts.SingleAsync(r => r.Id == id, Ct);
            receipt.Amount = 1m;
            receipt.PaidAmount = 50m;
            (await RefusedAsync(() => db.SaveChangesAsync(Ct))).Code.ShouldBe(PeriodCodes.Closed);
        }

        // And it cannot be deleted either.
        await using (var delete = Working())
        {
            var db = PersistenceFixture.Db(delete);
            db.Receipts.Remove(await db.Receipts.SingleAsync(r => r.Id == id, Ct));
            (await RefusedAsync(() => db.SaveChangesAsync(Ct))).Code.ShouldBe(PeriodCodes.Closed);
        }
    }

    [Fact]
    public async Task Reopening_a_period_lets_changes_through_again()
    {
        long id;
        await using (var scope = Working())
        {
            id = await PostAsync(scope, December15);
        }

        await ClosePeriodAsync(Open);
        await using (var system = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator)))
        {
            var db = PersistenceFixture.Db(system);
            (await db.Periods.SingleAsync(p => p.Id == Open, Ct)).Reopen("a correction is needed");
            await db.SaveChangesAsync(Ct);
        }

        await using var again = Working();
        var changed = PersistenceFixture.Db(again);
        (await changed.Receipts.SingleAsync(r => r.Id == id, Ct)).Amount = 5m;

        (await changed.SaveChangesAsync(Ct)).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_posted_transaction_cannot_be_moved_outside_its_period_by_changing_its_date()
    {
        long id;
        await using (var scope = Working())
        {
            id = await PostAsync(scope, December15);
        }

        await using var again = Working();
        var db = PersistenceFixture.Db(again);
        (await db.Receipts.SingleAsync(r => r.Id == id, Ct)).Date = new DateOnly(2027, 1, 5);

        (await RefusedAsync(() => db.SaveChangesAsync(Ct))).Code.ShouldBe(PeriodCodes.DateOutOfRange);
    }

    [Fact]
    public async Task A_transaction_can_never_be_moved_to_another_period()
    {
        long id;
        await using (var scope = Working())
        {
            id = await PostAsync(scope, December15);
        }

        await using var again = Working();
        var db = PersistenceFixture.Db(again);
        var receipt = await db.Receipts.SingleAsync(r => r.Id == id, Ct);
        db.Entry(receipt).Property(nameof(Receipt.FinancialPeriodId)).CurrentValue = Closed;

        await Should.ThrowAsync<OrgScopeViolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_correction_to_an_old_record_does_not_need_the_header_to_point_at_its_period()
    {
        long id;
        await using (var scope = Working())
        {
            id = await PostAsync(scope, December15);
        }

        // The user is looking at a closed period now; the record they correct belongs to the open one, and its own period decides.
        await using var elsewhere = Working(period: Closed);
        var db = PersistenceFixture.Db(elsewhere);
        (await db.Receipts.SingleAsync(r => r.Id == id, Ct)).Amount = 7m;

        (await db.SaveChangesAsync(Ct)).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_background_job_is_held_to_the_same_period_as_a_person()
    {
        await using var job = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Maintenance));
        var db = PersistenceFixture.Db(job);
        db.Receipts.Add(new Receipt { Date = new DateOnly(2026, 11, 10) }.In(1, 10, Closed));

        (await RefusedAsync(() => db.SaveChangesAsync(Ct))).Code.ShouldBe(PeriodCodes.Closed);
    }

    // ---- Locks and transactions --------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_close_waits_for_a_write_in_flight_and_nothing_can_be_written_after_it()
    {
        // Connection A: a write that has passed the period guard and is not yet committed.
        await using var writer = Working();
        var writerDb = PersistenceFixture.Db(writer);
        await using var transaction = await writerDb.Database.BeginTransactionAsync(Ct);
        writerDb.Receipts.Add(new Receipt { Date = December15, Amount = 10m });
        await writerDb.SaveChangesAsync(Ct);

        // Connection B: someone closes the period meanwhile. It has to wait for A.
        var close = Task.Run(async () => await ClosePeriodAsync(Open), Ct);
        var finishedEarly = await Task.WhenAny(close, Task.Delay(TimeSpan.FromMilliseconds(750), Ct)) == close;
        finishedEarly.ShouldBeFalse("a close must wait for the writes already under way");

        await transaction.CommitAsync(Ct);
        await close.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        // The write made it in before the close; the next one is too late.
        await using var reader = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));
        (await PersistenceFixture.Db(reader).Receipts.CountAsync(Ct)).ShouldBe(1);

        await using var late = Working();
        var lateDb = PersistenceFixture.Db(late);
        lateDb.Receipts.Add(new Receipt { Date = December15 });
        (await RefusedAsync(() => lateDb.SaveChangesAsync(Ct))).Code.ShouldBe(PeriodCodes.Closed);
    }

    [Fact]
    public async Task A_write_that_waits_for_a_close_in_progress_sees_the_period_closed()
    {
        // Connection B closes the period and has not committed yet.
        await using var closer = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var closerDb = PersistenceFixture.Db(closer);
        await using var transaction = await closerDb.Database.BeginTransactionAsync(Ct);
        (await closerDb.Periods.SingleAsync(p => p.Id == Open, Ct)).Close();
        await closerDb.SaveChangesAsync(Ct);

        // Connection A writes: its guard needs the period's row, so it waits for the close, then finds it closed.
        var write = Task.Run(async () =>
        {
            await using var scope = Working();
            var db = PersistenceFixture.Db(scope);
            db.Receipts.Add(new Receipt { Date = December15 });
            return await Should.ThrowAsync<PeriodViolationException>(() => db.SaveChangesAsync(Ct));
        }, Ct);

        var finishedEarly = await Task.WhenAny(write, Task.Delay(TimeSpan.FromMilliseconds(750), Ct)) == write;
        finishedEarly.ShouldBeFalse("the write waits for the close to finish rather than slip in beside it");

        await transaction.CommitAsync(Ct);

        (await write.WaitAsync(TimeSpan.FromSeconds(15), Ct)).Code.ShouldBe(PeriodCodes.Closed);
    }

    [Fact]
    public async Task A_save_with_no_transaction_of_its_own_opens_one_and_finishes_it()
    {
        await using var scope = Working();
        var db = PersistenceFixture.Db(scope);
        db.Receipts.Add(new Receipt { Date = December15 });

        await db.SaveChangesAsync(Ct);

        db.Database.CurrentTransaction.ShouldBeNull("the transaction that held the period's lock was committed with the rows");
        await using var reader = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.HealthCheck));
        (await PersistenceFixture.Db(reader).Receipts.CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_save_leaves_no_transaction_open_and_no_lock_behind()
    {
        await using (var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator)))
        {
            var db = PersistenceFixture.Db(scope);

            // The guard passes (the period is open); the database then refuses the row (branch 999 does not exist).
            db.Receipts.Add(new Receipt { Date = December15 }.In(1, 999, Open));
            await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));

            db.Database.CurrentTransaction.ShouldBeNull("the failed save's transaction was rolled back");
        }

        // Nothing holds the period any more: closing it does not wait.
        await ClosePeriodAsync(Open).WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    [Fact]
    public async Task A_refused_save_leaves_no_transaction_open_either()
    {
        await using var scope = Working(period: Closed);
        var db = PersistenceFixture.Db(scope);
        db.Receipts.Add(new Receipt { Date = new DateOnly(2026, 11, 10) });

        await RefusedAsync(() => db.SaveChangesAsync(Ct));

        db.Database.CurrentTransaction.ShouldBeNull();
    }

    [Fact]
    public async Task Inside_a_handlers_transaction_the_period_stays_locked_until_that_transaction_ends()
    {
        await using var scope = Working();
        var db = PersistenceFixture.Db(scope);
        await using (var transaction = await db.Database.BeginTransactionAsync(Ct))
        {
            db.Receipts.Add(new Receipt { Date = December15 });
            await db.SaveChangesAsync(Ct);

            db.Database.CurrentTransaction.ShouldBeSameAs(transaction, "the guard joined the caller's transaction and did not start its own");

            await transaction.CommitAsync(Ct);
        }

        db.Database.CurrentTransaction.ShouldBeNull();
    }

    // ---- The database holds the same line ----------------------------------------------------------------------------------

    [Fact]
    public async Task The_database_itself_refuses_a_row_whose_company_branch_and_period_disagree()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);

        // Raw SQL, no platform in between: the keys alone must hold.
        const string Insert = $"""
            INSERT INTO {TestDbContext.SchemaName}.receipts
                (id, created_by, created_at, is_deleted, company_id, branch_id, financial_period_id, date, amount, paid_amount)
            VALUES (@id, 1, now(), false, @company, @branch, @period, '2026-12-15', 1, 0)
            """;

        async Task<PostgresException?> TryAsync(long id, long company, long branch, long period)
        {
            await using var command = new NpgsqlCommand(Insert, connection);
            command.Parameters.AddWithValue("id", id);
            command.Parameters.AddWithValue("company", company);
            command.Parameters.AddWithValue("branch", branch);
            command.Parameters.AddWithValue("period", period);

            try
            {
                await command.ExecuteNonQueryAsync(Ct);
                return null;
            }
            catch (PostgresException exception)
            {
                return exception;
            }
        }

        (await TryAsync(9001, 1, 10, Open)).ShouldBeNull("company 1, its branch and its period agree");

        var foreignBranch = await TryAsync(9002, 1, 20, Open);
        foreignBranch.ShouldNotBeNull("branch 20 belongs to company 2");
        foreignBranch.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);

        var foreignPeriod = await TryAsync(9003, 1, 10, OtherCompanysPeriod);
        foreignPeriod.ShouldNotBeNull("period 200 belongs to company 2");
        foreignPeriod.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);

        var wrongCompany = await TryAsync(9004, 2, 10, Open);
        wrongCompany.ShouldNotBeNull("a row of company 2 cannot use company 1's branch and period");
        wrongCompany.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    // ---- Helpers -----------------------------------------------------------------------------------------------------------

    /// <summary>Closes a period the way the Financial Period screen will: the entity's own method, in a save of its own.</summary>
    private async Task ClosePeriodAsync(long periodId)
    {
        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var db = PersistenceFixture.Db(scope);
        (await db.Periods.SingleAsync(p => p.Id == periodId, Ct)).Close();
        await db.SaveChangesAsync(Ct);
    }
}
