using CompanyERP.Common.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Administration.Infrastructure.Persistence;

/// <summary>Creating and filling Administration's schema. Used by the DbMigrator and by tests; never by the running service.</summary>
public static class AdministrationDatabase
{
    public static Task MigrateAndSeedAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default) =>
        DatabaseMigration.MigrateAsync<AdministrationDbContext>(services, DatabaseRoles.AdministrationApp, logger, cancellationToken);
}
