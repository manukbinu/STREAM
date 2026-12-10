// Applies the EF Core migrations and the idempotent seed data of every service database, using the OWNER credentials (the
// application roles cannot create tables). It never drops anything and is safe to run repeatedly.
//
//   dotnet run --project CompanyERP/Tools/CompanyERP.DbMigrator            migrates mainDB and activitylog
//   dotnet run --project CompanyERP/Tools/CompanyERP.DbMigrator -- --test  migrates mainDB_test and activitylog_test
//   ERP_NEW_USER_PASSWORD=... dotnet run --project CompanyERP/Tools/CompanyERP.DbMigrator -- create-user --username <name> ...
//                                                                          makes a person to sign in as (development and tests only; see CreateUserCommand)
//
// Connection strings (ConnectionStrings:MainOwner, ConnectionStrings:ActivityOwner) come from user-secrets (written by
// scripts/db/setup-local.sh) or environment variables (ConnectionStrings__MainOwner), never from a file in the repository.

using CompanyERP.Administration.Infrastructure;
using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Audit.Infrastructure;
using CompanyERP.Audit.Infrastructure.Persistence;
using CompanyERP.DbMigrator;
using CompanyERP.Identity.Infrastructure;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// A command of its own: it never reaches the migration and the seed below.
if (args.Length > 0 && args[0] == CreateUserCommand.Name)
{
    return await CreateUserCommand.RunAsync(args[1..], Environment.GetEnvironmentVariable, Console.Out, Console.Error);
}

var useTestDatabases = args.Contains("--test");

var builder = Host.CreateApplicationBuilder();
// EF logs its "does the history table exist yet?" probe as a failure on a fresh database; that is expected, not an error.
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.None);
builder.Configuration.AddUserSecrets<Program>(optional: true);

var mainOwner = OwnerConnections.Resolve(builder.Configuration, "MainOwner", useTestDatabases);
var activityOwner = OwnerConnections.Resolve(builder.Configuration, "ActivityOwner", useTestDatabases);

// The services' contexts are registered as they are at run time; only the credentials differ.
builder.Configuration["ConnectionStrings:Identity"] = mainOwner;
builder.Configuration["ConnectionStrings:Administration"] = mainOwner;
builder.Configuration["ConnectionStrings:Audit"] = activityOwner;
builder.Configuration["Outbox:Enabled"] = "false"; // the migrator never dispatches

builder.Services.AddIdentityInfrastructure(builder.Configuration);
builder.Services.AddAdministrationInfrastructure(builder.Configuration);
builder.Services.AddAuditInfrastructure();

using var host = builder.Build(); // built, never started: no background services run
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("DbMigrator");

Console.WriteLine(useTestDatabases ? "Migrating the TEST databases (mainDB_test, activitylog_test)..." : "Migrating mainDB and activitylog...");

// The test databases get the catalog and the System Administrator role but no administrator, no look and no financial years: tests create the people, companies, years and settings they need.
await IdentityDatabase.MigrateAndSeedAsync(host.Services, logger, seedAdministrator: !useTestDatabases);
await AdministrationDatabase.MigrateAndSeedAsync(host.Services, logger, seedData: !useTestDatabases);
await AuditDatabase.MigrateAndSeedAsync(host.Services, logger);

Console.WriteLine("All databases are up to date.");
return 0;
