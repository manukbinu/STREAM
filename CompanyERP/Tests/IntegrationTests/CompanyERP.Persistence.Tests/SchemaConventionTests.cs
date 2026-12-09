using System.Globalization;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Persistence.Tests;

/// <summary>
/// The platform's database standards, checked against the real, migrated PostgreSQL schemas (not against the C# model): every table
/// in every service database has the eight audit columns with the exact types, <c>id</c> is the BIGINT primary key, and ids start at
/// 1000. A new table that forgets the convention fails here.
/// </summary>
public sealed class SchemaConventionTests
{
    private static readonly (string Name, string Type, bool Nullable)[] AuditColumns =
    [
        ("id", "bigint", false),
        ("created_by", "bigint", false),
        ("created_at", "timestamp with time zone", false),
        ("modified_by", "bigint", true),
        ("modified_at", "timestamp with time zone", true),
        ("deleted_by", "bigint", true),
        ("deleted_at", "timestamp with time zone", true),
        ("is_deleted", "boolean", false),
    ];

    private static readonly string[] MainSchemas = [DatabaseSchemas.Identity, DatabaseSchemas.Administration];
    private static readonly string[] ActivitySchemas = [DatabaseSchemas.Activity];

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString)
    {
        await TestDatabases.EnsureMigratedAsync();
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    private static async Task<List<string[]>> QueryAsync(NpgsqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var rows = new List<string[]>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? string.Empty : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)!)]);
        }

        return rows;
    }

    private static IEnumerable<(string ConnectionString, string[] Schemas)> Databases =>
    [
        (TestDatabases.MainOwner, MainSchemas),
        (TestDatabases.ActivityOwner, ActivitySchemas),
    ];

    [Fact]
    public async Task Every_table_in_every_database_has_the_eight_audit_columns_with_the_exact_types()
    {
        var checkedTables = new List<string>();
        var problems = new List<string>();

        foreach (var (connectionString, schemas) in Databases)
        {
            await using var connection = await OpenAsync(connectionString);

            var tables = await QueryAsync(connection, """
                SELECT table_schema, table_name FROM information_schema.tables
                WHERE table_type = 'BASE TABLE' AND table_schema = ANY(@schemas) AND table_name <> @history
                """, ("schemas", schemas), ("history", PersistenceConstants.MigrationsHistoryTable));

            foreach (var table in tables)
            {
                var qualified = $"{table[0]}.{table[1]}";
                checkedTables.Add(qualified);

                var columns = (await QueryAsync(connection, """
                    SELECT column_name, data_type, is_nullable, coalesce(column_default, '')
                    FROM information_schema.columns WHERE table_schema = @schema AND table_name = @table
                    """, ("schema", table[0]), ("table", table[1]))).ToDictionary(row => row[0]);

                foreach (var (name, type, nullable) in AuditColumns)
                {
                    if (!columns.TryGetValue(name, out var column))
                    {
                        problems.Add($"{qualified} is missing column {name}");
                        continue;
                    }

                    if (column[1] != type)
                    {
                        problems.Add($"{qualified}.{name} is {column[1]}, expected {type}");
                    }

                    if ((column[2] == "YES") != nullable)
                    {
                        problems.Add($"{qualified}.{name} nullable={column[2]}, expected {(nullable ? "YES" : "NO")}");
                    }
                }

                if (columns.TryGetValue("is_deleted", out var isDeleted) && isDeleted[3] != "false")
                {
                    problems.Add($"{qualified}.is_deleted must default to false but defaults to '{isDeleted[3]}'");
                }
            }
        }

        checkedTables.ShouldContain("identity.users");
        checkedTables.ShouldContain("identity.outbox_messages");
        checkedTables.ShouldContain("administration.outbox_messages");
        checkedTables.ShouldContain("activity.activity_logs");
        problems.ShouldBeEmpty("every table must follow the audit-column standard");
    }

    [Fact]
    public async Task Only_EF_Cores_own_migration_history_tables_are_exempt_and_they_exist_exactly_once_per_schema()
    {
        foreach (var (connectionString, schemas) in Databases)
        {
            await using var connection = await OpenAsync(connectionString);

            var history = await QueryAsync(connection, """
                SELECT table_schema FROM information_schema.tables
                WHERE table_name = @history AND table_schema = ANY(@schemas) ORDER BY 1
                """, ("history", PersistenceConstants.MigrationsHistoryTable), ("schemas", schemas));

            history.Select(row => row[0]).ShouldBe(schemas.OrderBy(s => s));
        }
    }

    [Fact]
    public async Task Id_is_the_bigint_primary_key_of_every_table()
    {
        var problems = new List<string>();

        foreach (var (connectionString, schemas) in Databases)
        {
            await using var connection = await OpenAsync(connectionString);

            var keys = await QueryAsync(connection, """
                SELECT n.nspname || '.' || c.relname, string_agg(a.attname, ',' ORDER BY a.attnum)
                FROM pg_index i
                JOIN pg_class c ON c.oid = i.indrelid
                JOIN pg_namespace n ON n.oid = c.relnamespace
                JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum = ANY(i.indkey)
                WHERE i.indisprimary AND n.nspname = ANY(@schemas) AND c.relname <> @history
                GROUP BY n.nspname, c.relname
                """, ("schemas", schemas), ("history", PersistenceConstants.MigrationsHistoryTable));

            problems.AddRange(keys.Where(row => row[1] != "id").Select(row => $"{row[0]} has primary key ({row[1]}), expected (id)"));
            keys.Count.ShouldBeGreaterThan(0);
        }

        problems.ShouldBeEmpty();
    }

    [Fact]
    public async Task Ids_start_at_1000_so_seeded_rows_below_that_never_collide()
    {
        await using var main = await OpenAsync(TestDatabases.MainOwner);
        var sequences = await QueryAsync(
            main,
            "SELECT schemaname, start_value::text, increment_by::text FROM pg_sequences WHERE sequencename = @name AND schemaname = ANY(@schemas) ORDER BY 1",
            ("name", PersistenceConstants.IdSequence),
            ("schemas", MainSchemas));
        sequences.Select(row => row[0]).ShouldBe([DatabaseSchemas.Administration, DatabaseSchemas.Identity]);
        sequences.ShouldAllBe(row => row[1] == "1000" && row[2] == PersistenceConstants.IdBlockSize.ToString(CultureInfo.InvariantCulture));

        await using var activity = await OpenAsync(TestDatabases.ActivityOwner);
        var identity = await QueryAsync(activity, "SELECT identity_start FROM information_schema.columns WHERE table_schema = 'activity' AND table_name = 'activity_logs' AND column_name = 'id'");
        identity.Single()[0].ShouldBe("1000");
    }

    [Fact]
    public async Task The_row_version_is_postgres_own_system_column_not_a_column_we_created()
    {
        await using var connection = await OpenAsync(TestDatabases.MainOwner);

        var created = await QueryAsync(connection, """
            SELECT count(*) FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = ANY(@schemas) AND a.attname = 'xmin' AND a.attnum > 0
            """, ("schemas", MainSchemas));

        created.Single()[0].ShouldBe("0");
    }

    [Fact]
    public async Task In_the_identity_schema_the_who_columns_are_real_references_to_users()
    {
        await using var connection = await OpenAsync(TestDatabases.MainOwner);

        var tables = (await QueryAsync(connection, """
            SELECT table_name FROM information_schema.tables
            WHERE table_schema = 'identity' AND table_type = 'BASE TABLE' AND table_name <> @history
            """, ("history", PersistenceConstants.MigrationsHistoryTable))).Select(row => row[0]).ToList();

        var problems = new List<string>();
        foreach (var table in tables)
        {
            foreach (var column in new[] { "created_by", "modified_by", "deleted_by" })
            {
                var references = await QueryAsync(connection, """
                    SELECT count(*) FROM pg_constraint k
                    JOIN pg_attribute a ON a.attrelid = k.conrelid AND a.attnum = ANY(k.conkey)
                    WHERE k.contype = 'f' AND k.conrelid = ('identity.' || @table)::regclass
                      AND k.confrelid = 'identity.users'::regclass AND a.attname = @column
                    """, ("table", table), ("column", column));

                if (references.Single()[0] != "1")
                {
                    problems.Add($"identity.{table}.{column} does not reference identity.users");
                }
            }
        }

        problems.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_system_identity_exists_cannot_sign_in_and_owns_the_seeded_rows()
    {
        await using var connection = await OpenAsync(TestDatabases.MainOwner);

        var system = (await QueryAsync(connection, "SELECT username, is_system::text, is_active::text, created_by::text FROM identity.users WHERE id = 1")).ShouldHaveSingleItem();

        system.ShouldBe(["system", "true", "false", "1"]);
    }
}
