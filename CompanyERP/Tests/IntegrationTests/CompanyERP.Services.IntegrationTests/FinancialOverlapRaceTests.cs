using System.Globalization;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.TestSupport;
using Npgsql;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Overlap and uniqueness are refused twice: by the handler, with a message on the fields (the tests of the endpoints), and by PostgreSQL, so that two administrators saving at
/// the same moment cannot both succeed. These tests are about the second: the constraints themselves, written to as the application's own role, and two requests that both looked
/// first and both wrote, one of which the database turns away and is told the same thing the first look would have said.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FinancialOverlapRaceTests(PlatformFixture platform)
{
    private async Task<(AdminPerson Admin, JsonElement Company)> WorkingAsync() => await FinancialKit.WorkingAsync(platform);

    private static string Day(int year, int month, int day) => new DateOnly(year, month, day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private const string InsertYear =
        """
        INSERT INTO administration.financial_years (id, company_id, code, normalized_code, name, start_date, end_date, status, is_active, created_by, created_at, is_deleted)
        VALUES (nextval('administration.id_hilo'), @company, @code, upper(@code), 'Made by the other request', @start::date, @end::date, 'Draft', true, @by, now(), @deleted)
        """;

    private const string InsertPeriod =
        """
        INSERT INTO administration.financial_periods (id, company_id, financial_year_id, sequence_number, code, normalized_code, name, start_date, end_date, status, is_active, created_by, created_at, is_deleted)
        VALUES (nextval('administration.id_hilo'), @company, @year, @number, @code, upper(@code), 'Made by the other request', @start::date, @end::date, 'Draft', true, @by, now(), @deleted)
        """;

    private static (string, object)[] YearRow(long company, string code, string start, string end, bool deleted = false) =>
        [("company", company), ("code", code), ("start", start), ("end", end), ("by", AdministrationResidue.FirstTestPersonId), ("deleted", deleted)];

    private static (string, object)[] PeriodRow(long company, long year, int number, string code, string start, string end, bool deleted = false) =>
        [("company", company), ("year", year), ("number", number), ("code", code), ("start", start), ("end", end), ("by", AdministrationResidue.FirstTestPersonId), ("deleted", deleted)];

    /// <summary>Runs a statement as the role the Administration service itself connects as, which cannot create anything and has no right on the extension the constraints use.</summary>
    private static async Task ExecuteAsApplicationAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.AdministrationApp);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(Ct);
    }

    // --- the constraints themselves --------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("2026-12-31", "2027-12-30", true)]
    [InlineData("2026-06-01", "2026-06-30", true)]
    [InlineData("2025-01-01", "2026-01-01", true)]
    [InlineData("2025-01-01", "2025-12-31", false)]
    [InlineData("2027-01-01", "2027-12-31", false)]
    public async Task The_database_refuses_two_live_years_of_one_company_that_share_a_day_and_allows_those_that_do_not(string start, string end, bool refused)
    {
        var (admin, company) = await WorkingAsync();
        await admin.MakeYearAsync(company.Id(), 2026, "none");

        var insert = () => ExecuteAsApplicationAsync(InsertYear, YearRow(company.Id(), AdminNames.Code("Raw"), start, end));

        if (refused)
        {
            var failure = await Should.ThrowAsync<PostgresException>(insert);
            failure.SqlState.ShouldBe(PostgresErrorCodes.ExclusionViolation);
            failure.ConstraintName.ShouldBe("ex_financial_years_no_overlap");
        }
        else
        {
            await insert();
        }
    }

    [Fact]
    public async Task The_same_days_in_another_company_are_fine_and_a_deleted_year_holds_no_days()
    {
        var (admin, company) = await WorkingAsync();
        var other = await admin.MakeCompanyAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");

        await ExecuteAsApplicationAsync(InsertYear, YearRow(other.Id(), AdminNames.Code("Raw"), "2026-01-01", "2026-12-31"));

        (await admin.DeleteAsync(YearUrl(year.Id()), company.Id())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await ExecuteAsApplicationAsync(InsertYear, YearRow(company.Id(), AdminNames.Code("Raw"), "2026-03-01", "2026-04-30"));

        // And a row that is born deleted does not hold them either.
        await ExecuteAsApplicationAsync(InsertYear, YearRow(company.Id(), AdminNames.Code("Raw"), "2026-03-01", "2026-04-30", deleted: true));
    }

    [Theory]
    [InlineData("2026-06-01", "2026-06-30", true)]
    [InlineData("2026-06-30", "2026-07-02", true)]
    [InlineData("2026-05-31", "2026-06-01", true)]
    [InlineData("2026-06-02", "2026-06-29", true)]
    [InlineData("2026-07-01", "2026-07-31", false)]
    [InlineData("2026-05-01", "2026-05-31", false)]
    public async Task The_database_refuses_two_live_periods_of_one_company_that_share_a_day_even_a_single_one_whichever_year_they_are_in(string start, string end, bool refused)
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var other = await admin.MakeYearAsync(company.Id(), 2027, "none");
        await ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(company.Id(), year.Id(), 6, AdminNames.Code("Jun"), "2026-06-01", "2026-06-30"));

        // The same days offered to another year of the same company.
        var insert = () => ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(company.Id(), other.Id(), 1, AdminNames.Code("Raw"), start, end));

        if (refused)
        {
            var failure = await Should.ThrowAsync<PostgresException>(insert);
            failure.SqlState.ShouldBe(PostgresErrorCodes.ExclusionViolation);
            failure.ConstraintName.ShouldBe("ex_financial_periods_no_overlap");
        }
        else
        {
            await insert();
        }
    }

    [Fact]
    public async Task A_period_in_the_same_days_of_another_company_or_that_is_deleted_is_not_an_overlap()
    {
        var (admin, company) = await WorkingAsync();
        var otherCompany = await admin.MakeCompanyAsync();
        admin.UseCompany(otherCompany.Id());
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
        var foreignYear = await admin.MakeYearAsync(otherCompany.Id(), 2026, "none");
        await ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(company.Id(), year.Id(), 1, AdminNames.Code("Jun"), "2026-06-01", "2026-06-30"));

        await ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(otherCompany.Id(), foreignYear.Id(), 1, AdminNames.Code("Jun"), "2026-06-01", "2026-06-30"));
        await ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(company.Id(), year.Id(), 2, AdminNames.Code("Jun"), "2026-06-01", "2026-06-30", deleted: true));
    }

    [Fact]
    public async Task A_period_cannot_be_put_in_a_year_of_another_company_whoever_writes_it_and_a_year_cannot_end_before_it_starts_nor_a_status_be_made_up()
    {
        var (admin, company) = await WorkingAsync();
        var otherCompany = await admin.MakeCompanyAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");

        var foreign = await Should.ThrowAsync<PostgresException>(() =>
            ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(otherCompany.Id(), year.Id(), 1, AdminNames.Code("P"), "2026-06-01", "2026-06-30")));
        foreign.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation, "its company and its year's company must be the same");

        var backwards = await Should.ThrowAsync<PostgresException>(() => ExecuteAsApplicationAsync(InsertYear, YearRow(company.Id(), AdminNames.Code("Raw"), "2030-12-31", "2030-01-01")));
        backwards.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);

        var sameDay = await Should.ThrowAsync<PostgresException>(() => ExecuteAsApplicationAsync(InsertYear, YearRow(company.Id(), AdminNames.Code("Raw"), "2031-01-01", "2031-01-01")));
        sameDay.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation, "a year ends after it starts");

        await ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(company.Id(), year.Id(), 1, AdminNames.Code("P"), "2026-06-01", "2026-06-01"));

        var invented = await Should.ThrowAsync<PostgresException>(() =>
            ExecuteAsApplicationAsync("UPDATE administration.financial_years SET status = 'Archived' WHERE id = @id", ("id", year.Id())));
        invented.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    [Fact]
    public async Task A_code_and_a_number_are_unique_among_the_live_periods_of_a_year_and_a_code_among_the_live_years_of_a_company_at_the_database_too()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");
        await admin.MakeYearAsync(company.Id(), 2027, "none", "TAKEN");
        await ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(company.Id(), year.Id(), 1, "JUN", "2026-06-01", "2026-06-30"));

        var sameCode = await Should.ThrowAsync<PostgresException>(() => ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(company.Id(), year.Id(), 2, "jun", "2026-07-01", "2026-07-31")));
        sameCode.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        sameCode.ConstraintName.ShouldBe("ux_financial_periods_financial_year_id_normalized_code");

        var sameNumber = await Should.ThrowAsync<PostgresException>(() => ExecuteAsApplicationAsync(InsertPeriod, PeriodRow(company.Id(), year.Id(), 1, "JUL", "2026-07-01", "2026-07-31")));
        sameNumber.ConstraintName.ShouldBe("ux_financial_periods_financial_year_id_sequence_number");

        var yearCode = await Should.ThrowAsync<PostgresException>(() => ExecuteAsApplicationAsync(InsertYear, YearRow(company.Id(), "taken", "2040-01-01", "2040-12-31")));
        yearCode.ConstraintName.ShouldBe("ux_financial_years_company_id_normalized_code");
    }

    // --- two requests that both looked first -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Two_requests_for_overlapping_years_cannot_both_win_and_the_one_the_database_turns_away_is_told_what_the_first_look_would_have_said()
    {
        var (admin, company) = await WorkingAsync();

        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                // The other request has made 2026 and has not committed: the handler of this one looks, and sees nothing.
                await AdminDb.ExecuteAsync(connection, transaction, InsertYear, YearRow(company.Id(), AdminNames.Code("Other"), "2026-01-01", "2026-12-31"));

                var request = admin.PostAsync(Years, YearForm(2026, pattern: "none"), company.Id());
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await request;
                var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "financial.year_overlap");
                problem.FieldsOf().ShouldBe(["endDate", "startDate"]);
                problem.FieldErrors("startDate").ShouldHaveSingleItem().ShouldContain("overlap another financial year");
            }
        }

        (await AdminDb.RowsAsync("SELECT count(*) FROM administration.financial_years WHERE company_id = @company AND is_deleted = false", ("company", company.Id())))[0][0].ShouldBe("1");
    }

    [Fact]
    public async Task Two_requests_for_the_same_new_year_code_cannot_both_win()
    {
        var (admin, company) = await WorkingAsync();
        var code = AdminNames.Code("Race");

        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                await AdminDb.ExecuteAsync(connection, transaction, InsertYear, YearRow(company.Id(), code, "2030-01-01", "2030-12-31"));

                var request = admin.PostAsync(Years, YearForm(2026, code, pattern: "none"), company.Id());
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await request;
                var problem = await response.ProblemAsync(HttpStatusCode.Conflict, "financial.code_taken");
                problem.FieldErrors("code").ShouldNotBeEmpty();
            }
        }
    }

    [Fact]
    public async Task Two_requests_for_overlapping_periods_cannot_both_win_and_neither_can_two_for_the_same_number()
    {
        var (admin, company) = await WorkingAsync();
        var year = await admin.MakeYearAsync(company.Id(), 2026, "none");

        var (connection, transaction) = await AdminDb.OpenTransactionAsync();
        await using (connection)
        {
            await using (transaction)
            {
                await AdminDb.ExecuteAsync(connection, transaction, InsertPeriod, PeriodRow(company.Id(), year.Id(), 6, AdminNames.Code("Other"), "2026-06-01", "2026-06-30"));

                var overlapping = admin.PostAsync(Periods, PeriodForm(year.Id(), 7, "2026-06-15", "2026-07-15"), company.Id());
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await overlapping;
                (await response.ProblemAsync(HttpStatusCode.Conflict, "financial.period_overlap")).FieldsOf().ShouldBe(["endDate", "startDate"]);
            }
        }

        var (connection2, transaction2) = await AdminDb.OpenTransactionAsync();
        await using (connection2)
        {
            await using (transaction2)
            {
                await AdminDb.ExecuteAsync(connection2, transaction2, InsertPeriod, PeriodRow(company.Id(), year.Id(), 9, AdminNames.Code("Nine"), "2026-09-01", "2026-09-30"));

                var sameNumber = admin.PostAsync(Periods, PeriodForm(year.Id(), 9, "2026-10-01", "2026-10-31"), company.Id());
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction2.CommitAsync(Ct);

                using var response = await sameNumber;
                (await response.ProblemAsync(HttpStatusCode.Conflict, "financial.sequence_taken")).FieldErrors("sequenceNumber").ShouldNotBeEmpty();
            }
        }
    }
}
