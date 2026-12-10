using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests.Permissions;

/// <summary>
/// Things that cannot be done to the shared test database without somebody else seeing them: making a person the only administrator, adding a page to the catalog. The test
/// does them inside a transaction that is never committed and calls the handlers of Identity directly, as the request pipeline would, so what is a fact for the test is never
/// a fact for anybody else using the same database.
/// </summary>
internal static class TransactionalHelpers
{
    /// <summary>
    /// A caller who holds every permission of the catalog and every company, as the request pipeline would give the handlers. <paramref name="alsoHolding"/> names the
    /// permissions of anything the test adds to the catalog, which a module administrator would hold the moment it was added.
    /// </summary>
    public static SecuritySnapshot EveryoneIs(long userId = 1000, params string[] alsoHolding) =>
        new(userId, "caller", "Caller", IsActive: true, MustChangePassword: false, Version: 1, [.. PermissionManifests.All.SelectMany(manifest => manifest.PermissionCodes()).Concat(alsoHolding).Order(StringComparer.Ordinal)], [])
        {
            Scope = new OrgScope(true, null, null, []),
        };

    /// <summary>
    /// Runs something in a unit of work that is never committed. Everyone who holds the System Administrator role and is not in <paramref name="keep"/> is switched off inside
    /// it, so the people named are the only active administrators there are. <paramref name="caller"/> is who the handlers believe is asking.
    /// </summary>
    public static async Task<T> AsTheOnlyAdministratorsAsync<T>(IServiceProvider identity, SecuritySnapshot caller, long[] keep, Func<IServiceProvider, IdentityDbContext, Task<T>> act)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);

        if (keep.Length > 0)
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                UPDATE identity.users SET is_active = false
                WHERE NOT (id = ANY({0})) AND is_active AND NOT is_deleted
                  AND id IN (SELECT ur.user_id FROM identity.user_roles ur JOIN identity.roles r ON r.id = ur.role_id
                             WHERE r.code = 'system-administrator' AND NOT ur.is_deleted AND NOT r.is_deleted)
                """,
                [keep],
                Ct);
        }

        var http = new DefaultHttpContext();
        http.Items["erp.security.snapshot"] = caller;
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = http;

        try
        {
            return await act(scope.ServiceProvider, db);
        }
        finally
        {
            accessor.HttpContext = null;
            await transaction.RollbackAsync(Ct);
        }
    }

    /// <summary>Runs something in a unit of work that is never committed, with nothing else changed first.</summary>
    public static Task<T> InARolledBackTransactionAsync<T>(IServiceProvider identity, SecuritySnapshot caller, Func<IServiceProvider, IdentityDbContext, Task<T>> act) =>
        AsTheOnlyAdministratorsAsync(identity, caller, [], act);
}
