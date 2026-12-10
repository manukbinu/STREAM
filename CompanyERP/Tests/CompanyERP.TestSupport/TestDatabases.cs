using System.Globalization;
using CompanyERP.Administration.Infrastructure;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Audit.Infrastructure;
using CompanyERP.Audit.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Identity.Infrastructure;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CompanyERP.TestSupport;

/// <summary>
/// The real local PostgreSQL test databases (<c>mainDB_test</c>, <c>activitylog_test</c>) created by <c>scripts/db/setup-local.sh</c>.
/// There is no Docker, so integration tests use these instead of containers. The local server trusts localhost connections, so
/// roles connect without a password; set <c>ERP_TEST_PGPASSWORD_{ROLE}</c> (for example <c>ERP_TEST_PGPASSWORD_ERP_MAIN_OWNER</c>),
/// <c>ERP_TEST_PGHOST</c> and <c>ERP_TEST_PGPORT</c> to run against a server that enforces passwords.
/// </summary>
public static class TestDatabases
{
    public const string MainDatabase = "mainDB_test";
    public const string ActivityDatabase = "activitylog_test";

    private static readonly Lazy<Task> Migration = new(MigrateAsync, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// The key of the PostgreSQL advisory lock that lets one test process at a time bring <c>mainDB_test</c> up to date. The test assemblies run side
    /// by side, and each starts by doing exactly this: migrations take their own lock, but the seed (the permission catalog is rewritten from the
    /// manifests, existing rows included) does not, and two processes rewriting the same rows at once would make the slower one fail every test it runs.
    /// </summary>
    private const long MigrationLockKey = 0x4552_505F_5445_5354; // "ERP_TEST"

    public static string MainOwner => ConnectionString(DatabaseRoles.MainOwner, MainDatabase);

    public static string ActivityOwner => ConnectionString(DatabaseRoles.ActivityOwner, ActivityDatabase);

    public static string IdentityApp => ConnectionString(DatabaseRoles.IdentityApp, MainDatabase);

    public static string AdministrationApp => ConnectionString(DatabaseRoles.AdministrationApp, MainDatabase);

    public static string ActivityApp => ConnectionString(DatabaseRoles.ActivityApp, ActivityDatabase);

    public static string ConnectionString(string role, string database) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = Environment.GetEnvironmentVariable("ERP_TEST_PGHOST") ?? "localhost",
            Port = int.Parse(Environment.GetEnvironmentVariable("ERP_TEST_PGPORT") ?? "5432", CultureInfo.InvariantCulture),
            Database = database,
            Username = role,
            Password = Environment.GetEnvironmentVariable($"ERP_TEST_PGPASSWORD_{role.ToUpperInvariant()}"),
        }.ConnectionString;

    /// <summary>
    /// Brings the test databases up to date, once per test run, with the same code the DbMigrator uses. Fails with an actionable
    /// message when the databases or roles do not exist yet.
    /// </summary>
    public static Task EnsureMigratedAsync() => Migration.Value;

    private static async Task ExecuteLockAsync(NpgsqlConnection gate, string function)
    {
        // The function is one of two constants of this class, never input.
#pragma warning disable CA2100
        await using var command = new NpgsqlCommand($"SELECT {function}(@key)", gate);
#pragma warning restore CA2100
        command.Parameters.AddWithValue("key", MigrationLockKey);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task MigrateAsync()
    {
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Identity"] = MainOwner,
                    ["ConnectionStrings:Administration"] = MainOwner,
                    ["ConnectionStrings:Audit"] = ActivityOwner,
                    ["Outbox:Enabled"] = "false",
                })
                .Build();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddIdentityInfrastructure(configuration);
            services.AddAdministrationInfrastructure(configuration);
            services.AddAuditInfrastructure();

            await using var provider = services.BuildServiceProvider();
            var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("TestDatabases");

            // Held on a connection of its own, and let go of explicitly: a pooled connection that is closed is reset, but that is not something to rely on.
            await using var gate = new NpgsqlConnection(MainOwner);
            await gate.OpenAsync();
            await ExecuteLockAsync(gate, "pg_advisory_lock");

            try
            {
                await IdentityDatabase.MigrateAndSeedAsync(provider, logger, seedAdministrator: false);
                await AdministrationDatabase.MigrateAndSeedAsync(provider, logger, seedData: false); // the companies and settings of the tests are their own: a test that wants a year or a look makes it
                await AuditDatabase.MigrateAndSeedAsync(provider, logger);
            }
            finally
            {
                await ExecuteLockAsync(gate, "pg_advisory_unlock");
            }
        }
        catch (NpgsqlException exception)
        {
            throw new InvalidOperationException(
                "The PostgreSQL test databases are not available. Make sure PostgreSQL is running (brew services start postgresql@17) " +
                $"and run scripts/db/setup-local.sh once to create the roles and the {MainDatabase} and {ActivityDatabase} databases. " +
                $"Original error: {exception.Message}",
                exception);
        }
    }
}
