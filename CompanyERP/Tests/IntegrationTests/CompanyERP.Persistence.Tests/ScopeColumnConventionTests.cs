using System.Globalization;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Persistence.Tests.Support;
using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Persistence.Tests;

/// <summary>
/// The table standard for company, branch and financial period columns, checked against the real PostgreSQL schemas: wherever a table has
/// <c>branch_id</c> or <c>financial_period_id</c> it is <c>BIGINT NOT NULL</c>, sits beside a <c>company_id</c>, is covered by a composite foreign
/// key to the referenced table's <c>(id, company_id)</c> (so the branch and the period belong to the row's own company), has an index and is not
/// deleted away from under a record. In the services' own schemas the branch tables are the lists and records of Operations; the test model's
/// schema, <c>infra_test</c>, proves the whole mechanism, and the exceptions below are the whole list.
/// </summary>
[Collection(PersistenceGroup.Name)]
public sealed class ScopeColumnConventionTests(PersistenceFixture fixture) : IAsyncLifetime
{
    private static readonly string[] Schemas = [DatabaseSchemas.Identity, DatabaseSchemas.Administration, TestDbContext.SchemaName];

    /// <summary>Tables allowed plain columns without keys, each for a stated reason.</summary>
    private static readonly Dictionary<string, string> Exceptions = new()
    {
        // (none yet in mainDB)
    };

    public ValueTask InitializeAsync() => new(fixture.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<List<string[]>> QueryAsync(string sql, string connectionString, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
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
            rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? string.Empty : FormatValue(reader.GetValue(i)))]);
        }

        return rows;
    }

    private static string FormatValue(object value) => value switch
    {
        string[] array => string.Join(",", array),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };

    private static Task<List<string[]>> MainAsync(string sql, params (string Name, object Value)[] parameters) => QueryAsync(sql, TestDatabases.MainOwner, parameters);

    private static async Task<List<(string Table, string Column)>> ScopeColumnsAsync(string column) =>
    [
        .. (await MainAsync("""
            SELECT c.table_schema || '.' || c.table_name, c.column_name
            FROM information_schema.columns c
            JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
            WHERE c.table_schema = ANY(@schemas) AND c.column_name = @column
            ORDER BY 1
            """, ("schemas", Schemas), ("column", column))).Select(row => (row[0], row[1])),
    ];

    [Fact]
    public async Task The_rule_sees_the_tables_it_is_meant_to_check()
    {
        var branch = (await ScopeColumnsAsync("branch_id")).Select(c => c.Table).ToList();
        var period = (await ScopeColumnsAsync("financial_period_id")).Select(c => c.Table).ToList();

        // A rule that finds nothing passes for the wrong reason.
        branch.ShouldBe([
            "administration.cost_sheets", "administration.customers", "administration.document_types", "administration.payment_schedules", "administration.price_comparisons", "administration.proposals",
            "administration.rfq_imports", "administration.rfqs", "administration.supplier_quotations", "administration.suppliers", "administration.terms_and_conditions",
            "infra_test.receipt_lines", "infra_test.receipts", "infra_test.tickets",
        ]);
        period.ShouldBe(["infra_test.receipt_lines", "infra_test.receipts", "infra_test.vouchers"]);
    }

    [Theory]
    [InlineData("branch_id")]
    [InlineData("financial_period_id")]
    [InlineData("company_id")]
    public async Task A_scope_column_is_bigint_not_null_and_indexed(string column)
    {
        var problems = new List<string>();

        foreach (var (table, _) in await ScopeColumnsAsync(column))
        {
            if (Exceptions.ContainsKey(table))
            {
                continue;
            }

            var meta = (await MainAsync("""
                SELECT data_type, is_nullable FROM information_schema.columns
                WHERE table_schema || '.' || table_name = @table AND column_name = @column
                """, ("table", table), ("column", column))).Single();

            if (meta[0] != "bigint" || meta[1] != "NO")
            {
                problems.Add($"{table}.{column} is {meta[0]} nullable={meta[1]}, expected bigint NOT NULL");
            }

            var indexed = (await MainAsync("""
                SELECT count(*) FROM pg_index i
                WHERE i.indrelid = @table::regclass
                  AND i.indkey[0] = (SELECT a.attnum FROM pg_attribute a WHERE a.attrelid = i.indrelid AND a.attname = @column)
                """, ("table", table), ("column", column))).Single()[0];

            if (indexed == "0")
            {
                problems.Add($"{table}.{column} has no index that starts with it");
            }
        }

        problems.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("branch_id", "branches")]
    [InlineData("financial_period_id", "financial_periods")]
    public async Task A_branch_or_period_column_sits_beside_company_id_under_a_composite_key_to_the_referenced_table(string column, string referenced)
    {
        var problems = new List<string>();

        foreach (var (table, _) in await ScopeColumnsAsync(column))
        {
            if (Exceptions.ContainsKey(table))
            {
                continue;
            }

            var company = await MainAsync("SELECT 1 FROM information_schema.columns WHERE table_schema || '.' || table_name = @table AND column_name = 'company_id'", ("table", table));
            if (company.Count == 0)
            {
                problems.Add($"{table} has {column} but no company_id");
                continue;
            }

            var keys = await MainAsync("""
                SELECT (SELECT string_agg(a.attname::text, ',' ORDER BY k.ord)
                          FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord) JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum),
                       con.confrelid::regclass::text,
                       (SELECT string_agg(a.attname::text, ',' ORDER BY k.ord)
                          FROM unnest(con.confkey) WITH ORDINALITY AS k(attnum, ord) JOIN pg_attribute a ON a.attrelid = con.confrelid AND a.attnum = k.attnum),
                       con.confdeltype::text
                FROM pg_constraint con
                WHERE con.contype = 'f' AND con.conrelid = @table::regclass
                """, ("table", table));

            var expectedColumns = $"{column},company_id";
            var key = keys.SingleOrDefault(row => row[0] == expectedColumns);
            if (key is null)
            {
                problems.Add($"{table} has no foreign key on ({expectedColumns})");
                continue;
            }

            if (key[1] != $"{TestDbContext.SchemaName}.{referenced}" && !key[1].EndsWith($".{referenced}", StringComparison.Ordinal) && key[1] != referenced)
            {
                problems.Add($"{table}: the key on ({expectedColumns}) refers to {key[1]}, expected {referenced}");
            }

            if (key[2] != "id,company_id")
            {
                problems.Add($"{table}: the key on ({expectedColumns}) refers to ({key[2]}), expected (id,company_id)");
            }

            if (key[3] != "r")
            {
                problems.Add($"{table}: the key on ({expectedColumns}) must restrict deletes, it is '{key[3]}'");
            }
        }

        problems.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_tables_the_scope_columns_refer_to_have_id_and_company_id_as_a_unique_key()
    {
        foreach (var table in new[] { "branches", "financial_periods" })
        {
            var unique = await MainAsync("""
                SELECT string_agg(a.attname::text, ',' ORDER BY k.ord)
                FROM pg_constraint con
                CROSS JOIN LATERAL unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
                JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = k.attnum
                WHERE con.contype = 'u' AND con.conrelid = @table::regclass
                GROUP BY con.oid
                """, ("table", $"{TestDbContext.SchemaName}.{table}"));

            unique.Select(row => row[0]).ShouldContain("id,company_id", $"{table} needs (id, company_id) as a key for the composite foreign keys");
        }
    }

    [Fact]
    public async Task The_activity_log_keeps_the_scope_as_plain_columns_because_it_records_what_was()
    {
        // activitylog is a separate database: no foreign key can reach it, and its columns are nullable on purpose
        // (an entry about a user has no branch and no period).
        var columns = await QueryAsync("""
            SELECT column_name, data_type, is_nullable FROM information_schema.columns
            WHERE table_schema = 'activity' AND table_name = 'activity_logs' AND column_name IN ('company_id', 'branch_id', 'financial_period_id')
            ORDER BY 1
            """, TestDatabases.ActivityOwner);

        columns.ShouldBe([["branch_id", "bigint", "YES"], ["company_id", "bigint", "YES"], ["financial_period_id", "bigint", "YES"]]);

        var foreignKeys = await QueryAsync("SELECT count(*) FROM pg_constraint WHERE contype = 'f' AND conrelid = 'activity.activity_logs'::regclass", TestDatabases.ActivityOwner);
        foreignKeys.Single()[0].ShouldBe("0");

        var index = await QueryAsync(
            "SELECT pg_get_indexdef(indexrelid) FROM pg_index WHERE indexrelid = 'activity.ix_activity_logs_period'::regclass", TestDatabases.ActivityOwner);
        index.Single()[0].ShouldContain("financial_period_id");
        index.Single()[0].ShouldContain("WHERE (financial_period_id IS NOT NULL)", Case.Sensitive, "only entries that belong to a period are indexed");
    }
}
