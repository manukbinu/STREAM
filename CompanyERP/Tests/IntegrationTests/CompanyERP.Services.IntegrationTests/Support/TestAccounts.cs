using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>A person made straight in the database, with a password the test knows.</summary>
internal sealed record TestUser(long Id, string Username, string Email, string Password);

/// <summary>
/// Creates the people, roles and rules a test needs by writing to Identity's database through its own DbContext, the way the
/// administration screens eventually will: so the change feed, the audit columns and everything else see exactly what production would.
/// </summary>
internal static class TestAccounts
{
    public const string DefaultPassword = "correct-horse-battery-staple";

    public static async Task<TestUser> CreateUserAsync(
        IServiceProvider identity,
        string? password = null,
        bool mustChangePassword = false,
        bool active = true,
        params string[] roleCodes)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var passwords = scope.ServiceProvider.GetRequiredService<IPasswordService>();

        var secret = password ?? DefaultPassword;
        var username = $"user-{Guid.NewGuid():N}"[..36];
        var user = User.Create(username, $"Test {username}", $"{username}@example.test", passwords.Hash(secret), mustChangePassword);
        if (!active)
        {
            _ = user.Deactivate();
        }

        db.Users.Add(user);
        foreach (var code in roleCodes)
        {
            var role = await db.Roles.SingleAsync(candidate => candidate.Code == code, Ct);
            db.UserRoles.Add(UserRole.Create(user.Id, role.Id));
        }

        await db.SaveChangesAsync(Ct);
        return new TestUser(user.Id, username, user.Email!, secret);
    }

    /// <summary>A role that grants the given actions on the given nodes (by code). Returns the role's code.</summary>
    public static async Task<string> CreateRoleAsync(IServiceProvider identity, params (string NodeCode, string ActionCode)[] grants)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        var role = Role.Create($"role-{Guid.NewGuid():N}"[..30], "A test role", null);
        db.Roles.Add(role);

        foreach (var (nodeCode, actionCode) in grants)
        {
            var node = await db.PermissionNodes.SingleAsync(candidate => candidate.Code == nodeCode, Ct);
            var action = await db.PermissionActions.SingleAsync(candidate => candidate.Code == actionCode, Ct);
            db.RoleGrants.Add(RoleGrant.Create(role.Id, node.Id, action.Id));
        }

        await db.SaveChangesAsync(Ct);
        return role.Code;
    }

    public static async Task AssignRoleAsync(IServiceProvider identity, long userId, string roleCode)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await db.Roles.SingleAsync(candidate => candidate.Code == roleCode, Ct);

        db.UserRoles.Add(UserRole.Create(userId, role.Id));
        await db.SaveChangesAsync(Ct);
    }

    public static async Task RemoveRoleAsync(IServiceProvider identity, long userId, string roleCode)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await db.Roles.SingleAsync(candidate => candidate.Code == roleCode, Ct);

        db.UserRoles.Remove(await db.UserRoles.SingleAsync(assignment => assignment.UserId == userId && assignment.RoleId == role.Id, Ct));
        await db.SaveChangesAsync(Ct);
    }

    public static async Task SetRoleActiveAsync(IServiceProvider identity, string roleCode, bool active)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var role = await db.Roles.SingleAsync(candidate => candidate.Code == roleCode, Ct);

        _ = active ? role.Activate() : role.Deactivate();
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>A direct grant or denial on one user.</summary>
    public static async Task RuleAsync(IServiceProvider identity, long userId, string nodeCode, string actionCode, PermissionEffect effect)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var node = await db.PermissionNodes.SingleAsync(candidate => candidate.Code == nodeCode, Ct);
        var action = await db.PermissionActions.SingleAsync(candidate => candidate.Code == actionCode, Ct);

        var existing = await db.UserPermissionRules.SingleOrDefaultAsync(rule => rule.UserId == userId && rule.NodeId == node.Id && rule.ActionId == action.Id, Ct);
        if (existing is null)
        {
            db.UserPermissionRules.Add(UserPermissionRule.Create(userId, node.Id, action.Id, effect, "integration test"));
        }
        else
        {
            existing.Change(effect, "integration test");
        }

        await db.SaveChangesAsync(Ct);
    }

    public static async Task RemoveRuleAsync(IServiceProvider identity, long userId, string nodeCode, string actionCode)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var node = await db.PermissionNodes.SingleAsync(candidate => candidate.Code == nodeCode, Ct);
        var action = await db.PermissionActions.SingleAsync(candidate => candidate.Code == actionCode, Ct);

        db.UserPermissionRules.Remove(await db.UserPermissionRules.SingleAsync(rule => rule.UserId == userId && rule.NodeId == node.Id && rule.ActionId == action.Id, Ct));
        await db.SaveChangesAsync(Ct);
    }

    public static async Task DeactivateUserAsync(IServiceProvider identity, long userId)
    {
        await using var scope = identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        _ = (await db.Users.SingleAsync(user => user.Id == userId, Ct)).Deactivate();
        await db.SaveChangesAsync(Ct);
    }

    public static async Task<T> ReadAsync<T>(IServiceProvider identity, Func<IdentityDbContext, Task<T>> query)
    {
        await using var scope = identity.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
    }
}
