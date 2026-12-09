using CompanyERP.Common.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Audit.Infrastructure.Persistence;

/// <summary>Creating the activity log's schema. Used by the DbMigrator and by tests; never by the running service.</summary>
public static class AuditDatabase
{
    public static Task MigrateAndSeedAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default) =>
        DatabaseMigration.MigrateAsync<AuditDbContext>(services, DatabaseRoles.ActivityApp, logger, cancellationToken);
}
