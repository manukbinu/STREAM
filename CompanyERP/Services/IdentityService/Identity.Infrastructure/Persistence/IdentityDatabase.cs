using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Identity.Infrastructure.Persistence;

/// <summary>Creating and filling Identity's schema. Used by the DbMigrator and by tests; never by the running service.</summary>
public static class IdentityDatabase
{
    public static async Task MigrateAndSeedAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        await DatabaseMigration.MigrateAsync<IdentityDbContext>(services, DatabaseRoles.IdentityApp, logger, cancellationToken);

        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        await SeedAsync(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), cancellationToken);
    }

    /// <summary>Makes sure the system identity exists (idempotent). Everything else in the platform can then point its audit columns at it.</summary>
    public static async Task SeedAsync(IdentityDbContext context, CancellationToken cancellationToken = default)
    {
        var exists = await context.Users.IncludeDeleted().AnyAsync(user => user.Id == SystemIdentity.SystemUserId, cancellationToken);
        if (exists)
        {
            return;
        }

        context.Users.Add(User.CreateSystem());
        await context.SaveChangesAsync(cancellationToken);
    }
}
