using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Roles;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;
using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>A role a person holds, with whether it is switched on (only a role that is on grants anything).</summary>
internal sealed record HeldRole(long Id, string Code, string Name, bool IsActive);

/// <summary>A direct rule of a person as it is stored.</summary>
internal sealed record StoredRule(long Id, long NodeId, string ActionCode, PermissionEffect Effect, string? Reason)
{
    public UserRuleInfo ToInfo() => new(NodeId, ActionCode, Effect, Reason);
}

/// <summary>What the permission screens read from the database, in the forms the pure rules take. Reading only: nothing here changes a thing.</summary>
internal static class PermissionReads
{
    /// <summary>The whole catalog, switched on or not, worked out for the rules that depend on it.</summary>
    public static async Task<PermissionCatalogIndex> CatalogAsync(IIdentityDb db, CancellationToken cancellationToken)
    {
        var nodes = await db.PermissionNodes.AsNoTracking()
            .Select(node => new CatalogNodeRow(node.Id, node.ParentId, node.Type, node.Code, node.Name, node.SortOrder, node.IsActive))
            .ToListAsync(cancellationToken);

        var permissions = await (
            from entry in db.PermissionEntries
            join action in db.PermissionActions on entry.ActionId equals action.Id
            select new CatalogPermissionInfo(entry.PageNodeId, action.Code, entry.Code, entry.IsActive)).ToListAsync(cancellationToken);

        var actions = await db.PermissionActions.AsNoTracking()
            .Select(action => new CatalogActionRow(action.Code, action.Name, action.SortOrder))
            .ToListAsync(cancellationToken);

        return new PermissionCatalogIndex(nodes, permissions, actions);
    }

    /// <summary>The roles the person holds, switched on or not (a deleted role is not held).</summary>
    public static async Task<List<HeldRole>> HeldRolesAsync(IIdentityDb db, long userId, CancellationToken cancellationToken) =>
        await (
            from assignment in db.UserRoles
            join role in db.Roles on assignment.RoleId equals role.Id
            where assignment.UserId == userId
            orderby role.Name, role.Id
            select new HeldRole(role.Id, role.Code, role.Name, role.IsActive)).ToListAsync(cancellationToken);

    /// <summary>What the given roles grant, in the form the evaluator takes (each grant carries its role's code).</summary>
    public static async Task<List<RoleGrantInfo>> RoleGrantsAsync(IIdentityDb db, IReadOnlyCollection<long> roleIds, CancellationToken cancellationToken) =>
        await (
            from grant in db.RoleGrants
            join role in db.Roles on grant.RoleId equals role.Id
            join action in db.PermissionActions on grant.ActionId equals action.Id
            where roleIds.Contains(grant.RoleId)
            select new RoleGrantInfo(role.Code, grant.NodeId, action.Code)).ToListAsync(cancellationToken);

    /// <summary>The direct rules of a person, most specific place first only by the menu's order (the caller sorts).</summary>
    public static async Task<List<StoredRule>> RulesAsync(IIdentityDb db, long userId, CancellationToken cancellationToken) =>
        await (
            from rule in db.UserPermissionRules.AsNoTracking()
            join action in db.PermissionActions on rule.ActionId equals action.Id
            where rule.UserId == userId
            orderby rule.Id
            select new StoredRule(rule.Id, rule.NodeId, action.Code, rule.Effect, rule.Reason)).ToListAsync(cancellationToken);

    /// <summary>The ids of the people who hold the System Administrator role and may act: switched on, and not the platform's own identity.</summary>
    public static async Task<List<long>> ActiveAdministratorIdsAsync(IIdentityDb db, CancellationToken cancellationToken) =>
        await (
            from assignment in db.UserRoles
            join role in db.Roles on assignment.RoleId equals role.Id
            join user in db.Users on assignment.UserId equals user.Id
            where role.Code == SystemRoles.SystemAdministrator && user.IsActive && !user.IsSystem
            select user.Id).Distinct().ToListAsync(cancellationToken);

    /// <summary>Everything the rule that keeps somebody able to administer needs to know about each of those people: what their roles grant and the rules they have.</summary>
    public static async Task<List<AdministratorAccess>> AdministratorsAsync(IIdentityDb db, CancellationToken cancellationToken)
    {
        var ids = await ActiveAdministratorIdsAsync(db, cancellationToken);
        if (ids.Count == 0)
        {
            return [];
        }

        var held = await (
            from assignment in db.UserRoles
            join role in db.Roles on assignment.RoleId equals role.Id
            where ids.Contains(assignment.UserId) && role.IsActive
            select new { assignment.UserId, role.Id }).ToListAsync(cancellationToken);

        var grants = await RoleGrantReader.ForRolesAsync(db, [.. held.Select(entry => entry.Id).Distinct()], cancellationToken);
        var grantsByRole = grants.ToDictionary(role => role.RoleId, role => role.Grants);

        var rules = await (
            from rule in db.UserPermissionRules
            join action in db.PermissionActions on rule.ActionId equals action.Id
            where ids.Contains(rule.UserId)
            select new { rule.UserId, Info = new UserRuleInfo(rule.NodeId, action.Code, rule.Effect, rule.Reason) }).ToListAsync(cancellationToken);

        return
        [
            .. ids.Select(id => new AdministratorAccess(
                id,
                [.. held.Where(entry => entry.UserId == id).SelectMany(entry => grantsByRole.GetValueOrDefault(entry.Id) ?? [])],
                [.. rules.Where(rule => rule.UserId == id).Select(rule => rule.Info)])),
        ];
    }

    /// <summary>The active roles' grants of a person, whatever the roles are called: what the evaluator is given besides their own rules.</summary>
    public static async Task<List<RoleGrantInfo>> GrantsOfActiveRolesAsync(IIdentityDb db, IEnumerable<HeldRole> held, CancellationToken cancellationToken) =>
        await RoleGrantsAsync(db, [.. held.Where(role => role.IsActive).Select(role => role.Id)], cancellationToken);
}
