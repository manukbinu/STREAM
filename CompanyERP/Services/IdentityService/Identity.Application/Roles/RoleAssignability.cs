using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Authorization.Evaluation;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Roles;

/// <summary>A role and what it grants, as the evaluator reads grants (each carries the role's code).</summary>
public sealed record RoleGrants(long RoleId, string RoleCode, IReadOnlyList<RoleGrantInfo> Grants);

/// <summary>
/// Whether the caller may give a role to someone, or take it away: they hold every permission it grants. Nobody gives what they do not have, so a person with the
/// right to manage access still cannot make anyone, themselves included, more powerful than they are.
///
/// What a role grants is worked out with the one evaluator, on that role's grants alone (no person's own rules, no other role), so it is exactly the set of permissions
/// whoever holds the role gets from it. The caller's permissions are the ones in their own snapshot, the set every endpoint enforces. A role that grants nothing
/// can be given by anyone who may manage access at all. Whether the role is switched on does not matter: switching it on later would grant the same.
/// </summary>
public static class RoleAssignability
{
    /// <summary>The flat permission codes the role grants, sorted.</summary>
    public static IReadOnlyList<string> GrantedCodes(PermissionCatalogView catalog, RoleGrants role) =>
        PermissionEvaluator.Evaluate(catalog, [.. role.Grants], []).AllowedCodes;

    /// <summary>Whether the caller holds every one of the permissions the role grants. No caller holds nothing.</summary>
    public static bool CanAssign(PermissionCatalogView catalog, RoleGrants role, SecuritySnapshot? caller) =>
        caller is not null && GrantedCodes(catalog, role).All(caller.Allows);

    /// <summary>The ids of the roles the caller may give or take away.</summary>
    public static IReadOnlySet<long> Assignable(PermissionCatalogView catalog, IEnumerable<RoleGrants> roles, SecuritySnapshot? caller) =>
        roles.Where(role => CanAssign(catalog, role, caller)).Select(role => role.RoleId).ToHashSet();
}

/// <summary>Reads the permission catalog and the grants of roles from the database, in the form the evaluator takes.</summary>
internal static class RoleGrantReader
{
    public static async Task<PermissionCatalogView> CatalogAsync(IIdentityDb db, CancellationToken cancellationToken)
    {
        var nodes = await db.PermissionNodes.AsNoTracking()
            .Select(node => new CatalogNodeInfo(node.Id, node.ParentId, node.Type, node.Code, node.IsActive))
            .ToListAsync(cancellationToken);

        var permissions = await (
            from entry in db.PermissionEntries
            join action in db.PermissionActions on entry.ActionId equals action.Id
            select new CatalogPermissionInfo(entry.PageNodeId, action.Code, entry.Code, entry.IsActive)).ToListAsync(cancellationToken);

        return new PermissionCatalogView(nodes, permissions);
    }

    /// <summary>What each of the given roles grants (every live role when none are named), with the roles that grant nothing included.</summary>
    public static async Task<List<RoleGrants>> ForRolesAsync(IIdentityDb db, IReadOnlyCollection<long>? roleIds, CancellationToken cancellationToken)
    {
        var query = db.Roles.AsNoTracking();
        if (roleIds is not null)
        {
            query = query.Where(role => roleIds.Contains(role.Id));
        }

        var roles = await query.Select(role => new { role.Id, role.Code }).ToListAsync(cancellationToken);

        var ids = roles.Select(role => role.Id).ToList();
        var grants = await (
            from grant in db.RoleGrants
            join action in db.PermissionActions on grant.ActionId equals action.Id
            where ids.Contains(grant.RoleId)
            select new { grant.RoleId, grant.NodeId, ActionCode = action.Code }).ToListAsync(cancellationToken);

        var byRole = grants.ToLookup(grant => grant.RoleId);
        return [.. roles.Select(role => new RoleGrants(role.Id, role.Code, [.. byRole[role.Id].Select(grant => new RoleGrantInfo(role.Code, grant.NodeId, grant.ActionCode))]))];
    }
}
