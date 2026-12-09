using CompanyERP.Identity.Infrastructure;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CompanyERP.DbMigrator;

/// <summary>What the command line of <c>create-user</c> asked for.</summary>
internal sealed record CreateUserArguments(
    string Username,
    string? DisplayName,
    string? Email,
    IReadOnlyList<string> Roles,
    bool MustChangePassword,
    bool UseTestDatabases,
    bool AllCompanies = false);

/// <summary>
/// <c>create-user</c>: makes a person who can sign in, so end-to-end tests and a developer have someone to sign in as while the application has
/// no way to create users. For development and the test databases only, and it does nothing but that: the normal migration and seed never run.
///
/// <code>
/// ERP_NEW_USER_PASSWORD=... dotnet run --project CompanyERP/Tools/CompanyERP.DbMigrator -- create-user --username ada [--display-name "Ada L"]
///     [--email ada@example.test] [--role system-administrator]... [--all-companies] [--must-change-password] [--test]
/// </code>
///
/// <c>--all-companies</c> lets the person use every company, present and future, as the bootstrap administrator does (the application has no way to give that to anyone,
/// on purpose). Like a role it is only ever added: doing it again without the flag leaves it.
///
/// The password is read from the environment variable and nowhere else, so it is never in a command line (which any other process can read, and
/// the shell remembers) and never printed. The only output of a success is <c>created user 'ada'</c> or <c>updated user 'ada'</c>. The database
/// must already be migrated (<c>scripts/db/migrate.sh</c>). Exit code: 0 done, 1 refused or failed, 2 the command line is wrong.
/// </summary>
internal static class CreateUserCommand
{
    public const string Name = "create-user";

    public const string PasswordVariable = "ERP_NEW_USER_PASSWORD";

    private static readonly string[] EnvironmentVariables = ["DOTNET_ENVIRONMENT", "ASPNETCORE_ENVIRONMENT"];

    private const string Usage =
        $"Usage: {PasswordVariable}=<password> create-user --username <name> [--display-name <name>] [--email <address>] [--role <code>]... [--all-companies] [--must-change-password] [--test]";

    /// <summary>Reads the command line (everything after <c>create-user</c>). A message instead when it cannot be understood.</summary>
    public static (CreateUserArguments? Arguments, string? Problem) Parse(IReadOnlyList<string> args)
    {
        string? username = null, displayName = null, email = null;
        var roles = new List<string>();
        bool mustChange = false, test = false, allCompanies = false;

        for (var index = 0; index < args.Count; index++)
        {
            var option = args[index];

            switch (option)
            {
                case "--must-change-password":
                    mustChange = true;
                    continue;
                case "--test":
                    test = true;
                    continue;
                case "--all-companies":
                    allCompanies = true;
                    continue;
                case "--password":
                    return (null, $"The password is never taken from the command line: set the environment variable {PasswordVariable}.");
                case not ("--username" or "--display-name" or "--email" or "--role"):
                    return (null, $"Unknown argument '{option}'.");
            }

            // Every other option takes the next word as its value; a value that looks like an option is a forgotten one.
            if (index + 1 >= args.Count || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return (null, $"{option} needs a value.");
            }

            var value = args[++index];
            switch (option)
            {
                case "--username":
                    username = value;
                    break;
                case "--display-name":
                    displayName = value;
                    break;
                case "--email":
                    email = value;
                    break;
                default:
                    roles.Add(value);
                    break;
            }
        }

        return string.IsNullOrWhiteSpace(username)
            ? (null, "--username is required.")
            : (new CreateUserArguments(username, displayName, email, roles, mustChange, test, allCompanies), null);
    }

    /// <summary>
    /// Why the command must not run here, or null when it may. It runs when the environment is Development (<c>DOTNET_ENVIRONMENT</c> and
    /// <c>ASPNETCORE_ENVIRONMENT</c> unset count as a developer's machine, where neither is set), or when it is aimed at the test databases.
    /// If either variable names another environment it refuses, whatever the other says.
    /// </summary>
    public static string? Refusal(Func<string, string?> environment, bool useTestDatabases)
    {
        if (useTestDatabases)
        {
            return null;
        }

        var named = EnvironmentVariables
            .Select(variable => environment(variable)?.Trim())
            .Where(value => !string.IsNullOrEmpty(value))
            .ToList();

        return named.All(value => string.Equals(value, Environments.Development, StringComparison.OrdinalIgnoreCase))
            ? null
            : $"create-user is for development and tests only, and the environment is '{named.First(value => !string.Equals(value, Environments.Development, StringComparison.OrdinalIgnoreCase))}'. " +
              "Run it where DOTNET_ENVIRONMENT is Development, or add --test to use the test databases.";
    }

    /// <param name="args">The command line after <c>create-user</c>.</param>
    /// <param name="environment">Where environment variables are read from (the real environment, in the tool).</param>
    /// <param name="configuration">Added on top of the usual configuration. Tests supply connection strings here; the tool leaves it out.</param>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        Func<string, string?> environment,
        TextWriter output,
        TextWriter error,
        IConfiguration? configuration = null,
        CancellationToken cancellationToken = default)
    {
        var (parsed, problem) = Parse(args);
        if (parsed is null)
        {
            await error.WriteLineAsync(problem);
            await error.WriteLineAsync(Usage);
            return 2;
        }

        // Before anything else is looked at: not the password, not the database.
        if (Refusal(environment, parsed.UseTestDatabases) is { } refusal)
        {
            await error.WriteLineAsync(refusal);
            return 1;
        }

        var password = environment(PasswordVariable);
        if (string.IsNullOrEmpty(password))
        {
            await error.WriteLineAsync($"Set the environment variable {PasswordVariable} to the password the person will sign in with.");
            await error.WriteLineAsync(Usage);
            return 2;
        }

        try
        {
            var builder = Host.CreateApplicationBuilder();
            builder.Configuration.AddUserSecrets<Program>(optional: true);
            if (configuration is not null)
            {
                builder.Configuration.AddConfiguration(configuration);
            }

            // Nothing but warnings: the answer is one line.
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole();
            builder.Logging.SetMinimumLevel(LogLevel.Warning);

            builder.Configuration["ConnectionStrings:Identity"] = OwnerConnections.Resolve(builder.Configuration, "MainOwner", parsed.UseTestDatabases);
            builder.Configuration["Outbox:Enabled"] = "false"; // never dispatches: the host is built, not started

            builder.Services.AddIdentityInfrastructure(builder.Configuration);
            using var host = builder.Build();

            var result = await IdentityDatabase.CreateUserAsync(
                host.Services,
                new NewUserRequest(parsed.Username, password, parsed.DisplayName, parsed.Email, parsed.Roles, parsed.MustChangePassword, parsed.AllCompanies),
                cancellationToken);

            if (result.IsFailure)
            {
                await error.WriteLineAsync(Describe(result.Error));
                return 1;
            }

            await output.WriteLineAsync($"{(result.Value == NewUserOutcome.Created ? "created" : "updated")} user '{parsed.Username.Trim()}'");
            return 0;
        }
        catch (Exception exception) when (exception is InvalidOperationException or NpgsqlException)
        {
            // The message of one of these is about the setup (a missing connection string, a database that is not there or not migrated), never about the password.
            await error.WriteLineAsync($"create-user failed: {exception.Message} If the schema is not there yet, run scripts/db/migrate.sh first.");
            return 1;
        }
    }

    /// <summary>The error as one or more lines: the message, then what is wrong with each field.</summary>
    private static string Describe(CompanyERP.SharedKernel.Results.Error failure) =>
        failure.FieldErrors is { Count: > 0 } fields
            ? string.Join(Environment.NewLine, fields.SelectMany(field => field.Value))
            : failure.Message;
}
