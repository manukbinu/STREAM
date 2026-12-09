using Microsoft.Extensions.Configuration;
using Npgsql;

namespace CompanyERP.DbMigrator;

/// <summary>The owner credentials, from user-secrets or the environment, and which databases they are pointed at.</summary>
internal static class OwnerConnections
{
    /// <summary>
    /// <c>ConnectionStrings:{name}</c>, with <c>_test</c> added to the database name when the test databases are meant. Never a file in the
    /// repository: the owner credentials are secrets.
    /// </summary>
    public static string Resolve(IConfiguration configuration, string name, bool useTestDatabases)
    {
        var connectionString = configuration.GetConnectionString(name)
            ?? throw new InvalidOperationException(
                $"ConnectionStrings:{name} is not configured. In Development run scripts/db/setup-local.sh; elsewhere set the environment variable ConnectionStrings__{name} to the owner credentials.");

        if (!useTestDatabases)
        {
            return connectionString;
        }

        var parts = new NpgsqlConnectionStringBuilder(connectionString);
        parts.Database += "_test";
        return parts.ConnectionString;
    }
}
