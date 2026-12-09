using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Identity.Infrastructure.Persistence;

/// <summary>Creating and filling Identity's schema. Used by the DbMigrator and by tests; never by the running service.</summary>
public static class IdentityDatabase
{
    /// <summary>
    /// Brings the schema up to date and seeds it: the system identity, the permission catalog from the modules' manifests, the System
    /// Administrator role and, if asked to, the first administrator (from <c>Bootstrap:*</c> configuration). The test databases do not get one:
    /// tests create the people they need.
    /// </summary>
    public static async Task MigrateAndSeedAsync(IServiceProvider services, ILogger logger, bool seedAdministrator = true, CancellationToken cancellationToken = default)
    {
        await DatabaseMigration.MigrateAsync<IdentityDbContext>(services, DatabaseRoles.IdentityApp, logger, cancellationToken);

        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        await SeedAsync(context, cancellationToken);
        await IdentitySeed.SyncCatalogAsync(context, PermissionManifests.All, cancellationToken);
        await IdentitySeed.SeedSystemAdministratorRoleAsync(context, cancellationToken);

        if (seedAdministrator)
        {
            var bootstrap = scope.ServiceProvider.GetRequiredService<IConfiguration>().GetSection(BootstrapOptions.SectionName).Get<BootstrapOptions>() ?? new BootstrapOptions();
            await IdentitySeed.SeedAdministratorAsync(
                context,
                scope.ServiceProvider.GetRequiredService<IPasswordService>(),
                scope.ServiceProvider.GetRequiredService<AuthSettings>(),
                bootstrap,
                logger,
                cancellationToken);
        }
    }

    /// <summary>
    /// Creates a person, or brings an existing one back to a known state (see <see cref="IdentitySeed.CreateOrUpdateUserAsync"/>), with the real password
    /// hasher and the password policy of <c>Auth</c> in configuration. For the development and test command of the DbMigrator, and for tests that need
    /// a person who signs in: it assumes the schema is already migrated and never migrates or seeds anything else.
    /// </summary>
    public static async Task<Result<NewUserOutcome>> CreateUserAsync(IServiceProvider services, NewUserRequest request, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.Migrator);

        return await IdentitySeed.CreateOrUpdateUserAsync(
            scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
            scope.ServiceProvider.GetRequiredService<IPasswordService>(),
            scope.ServiceProvider.GetRequiredService<AuthSettings>(),
            request,
            cancellationToken);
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
