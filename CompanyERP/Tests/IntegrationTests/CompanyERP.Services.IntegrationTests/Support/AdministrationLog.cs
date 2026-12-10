using System.Globalization;
using System.Text.Json;
using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>One entry of the activity log, as the Activity Log screen will read it.</summary>
internal sealed record LogEntry(
    string Type,
    string? Module,
    string? Section,
    string? Entity,
    string? RecordId,
    long? UserId,
    long? CompanyId,
    long? BranchId,
    long? FinancialPeriodId,
    string Description,
    JsonElement? Old,
    JsonElement? New,
    JsonElement? Metadata);

/// <summary>Reads the real activity log database of the tests, to see what a request left in it. The log is append-only and shared, so a test looks for its own records.</summary>
internal static class AdminLog
{
    private const string Select = """
        SELECT activity_type, module_name, section_name, entity_name, record_id, user_id, company_id, branch_id, financial_period_id,
               action_description, old_values::text, new_values::text, additional_metadata::text
        FROM activity.activity_logs
        """;

    /// <summary>The entries about one record, oldest first (by when it happened: a batch is not promised to be stored in the order it was written).</summary>
    public static Task<List<LogEntry>> OfRecordAsync(string entity, long recordId) =>
        ReadAsync($"{Select} WHERE entity_name = @entity AND record_id = @record ORDER BY activity_date_time, id", ("entity", entity), ("record", recordId.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The entries of one type made by one person, oldest first.</summary>
    public static Task<List<LogEntry>> OfTypeByAsync(string activityType, long userId) =>
        ReadAsync($"{Select} WHERE activity_type = @type AND user_id = @user ORDER BY activity_date_time, id", ("type", activityType), ("user", userId));

    /// <summary>The entries of any of these types made by one person, oldest first.</summary>
    public static Task<List<LogEntry>> OfTypesByAsync(string[] activityTypes, long userId) =>
        ReadAsync($"{Select} WHERE activity_type = ANY(@types) AND user_id = @user ORDER BY activity_date_time, id", ("types", activityTypes), ("user", userId));

    /// <summary>The entries about one financial period (the ones that carry its id), oldest first.</summary>
    public static Task<List<LogEntry>> OfPeriodAsync(long periodId) =>
        ReadAsync($"{Select} WHERE financial_period_id = @period ORDER BY activity_date_time, id", ("period", periodId));

    private static async Task<List<LogEntry>> ReadAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var entries = new List<LogEntry>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            entries.Add(new LogEntry(
                reader.GetString(0),
                Text(reader, 1),
                Text(reader, 2),
                Text(reader, 3),
                Text(reader, 4),
                Number(reader, 5),
                Number(reader, 6),
                Number(reader, 7),
                Number(reader, 8),
                reader.GetString(9),
                Json(reader, 10),
                Json(reader, 11),
                Json(reader, 12)));
        }

        return entries;
    }

    private static string? Text(NpgsqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static long? Number(NpgsqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);

    private static JsonElement? Json(NpgsqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : JsonDocument.Parse(reader.GetString(ordinal)).RootElement.Clone();
}

/// <summary>What the Administration tables and outbox hold, read straight from the database the way a person with a database client would.</summary>
internal static class AdminDb
{
    public static async Task<List<string[]>> RowsAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var rows = new List<string[]>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(index => reader.IsDBNull(index) ? string.Empty : Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture)!)]);
        }

        return rows;
    }

    public static async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>Takes every financial year and period of a company out of the tables (periods first: they belong to their years). For a test that wants a company with none.</summary>
    public static async Task RemoveFinancialYearsOfAsync(long companyId)
    {
        await ExecuteAsync("DELETE FROM administration.financial_periods WHERE company_id = @company", ("company", companyId));
        await ExecuteAsync("DELETE FROM administration.financial_years WHERE company_id = @company", ("company", companyId));
    }

    /// <summary>A transaction of somebody else, as the owner, that the test keeps open: what another request of the service would be in the middle of.</summary>
    public static async Task<(NpgsqlConnection Connection, NpgsqlTransaction Transaction)> OpenTransactionAsync()
    {
        var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        return (connection, await connection.BeginTransactionAsync(Ct));
    }

    public static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>
    /// Waits until a request of the service is stuck behind a transaction a test holds (PostgreSQL says so: a lock that is not granted), so the moment to let
    /// the transaction go is the moment the request has read the old state and tried to write: the race, made to happen every time. (If something else of the
    /// shared database is waiting for a lock just then, the test lets go a moment early, and the request meets the finished change instead: the answer is the same.)
    /// </summary>
    public static async Task WaitUntilARequestIsBlockedAsync()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();

        while (clock.Elapsed < TimeSpan.FromSeconds(15))
        {
            var blocked = await RowsAsync("SELECT count(*) FROM pg_locks WHERE NOT granted AND locktype IN ('transactionid', 'tuple')");
            if (blocked[0][0] != "0")
            {
                return;
            }

            await Task.Delay(20, Ct);
        }

        Assert.Fail("the request never reached the lock the test was holding");
    }

    /// <summary>The changes of companies and branches queued for Identity about one record, oldest first: the payload as stored, with its status.</summary>
    public static async Task<List<(JsonElement Event, string Status)>> OrgEventsOfAsync(string entity, long id)
    {
        var rows = await RowsAsync(
            """
            SELECT payload::text, status FROM administration.outbox_messages
            WHERE destination = 'identity' AND payload ->> 'entity' = @entity AND (payload ->> 'id')::bigint = @id
            ORDER BY id
            """,
            ("entity", entity),
            ("id", id));

        return [.. rows.Select(row => (JsonDocument.Parse(row[0]).RootElement.Clone(), row[1]))];
    }
}
