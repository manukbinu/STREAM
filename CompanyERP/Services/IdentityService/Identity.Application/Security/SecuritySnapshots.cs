using CompanyERP.Common.Application.Messaging;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Application.Organization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Identity.Application.Security;

/// <summary>Builds a user's security snapshot from the database with the one evaluator. What Identity enforces for itself and what it tells every other service.</summary>
internal sealed class SecuritySnapshotBuilder(IIdentityDb db, IAuthzChangeFeed feed, AuthSettings settings, TimeProvider time)
{
    /// <returns>The snapshot, or null if there is no such user (never existed, or deleted).</returns>
    public async Task<SecuritySnapshot?> BuildAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var now = time.GetUtcNow();

        // The roles the person holds. Only those that are switched on grant anything, but the version must follow all of them: switching a role off is a change to
        // what the person may do, and its entry in the change feed is found by the role's id, which an inactive role would no longer be searched by.
        var held = await (
            from assignment in db.UserRoles
            join role in db.Roles on assignment.RoleId equals role.Id
            where assignment.UserId == userId
            select new { role.Id, role.Code, role.IsActive }).ToListAsync(cancellationToken);
        var roles = held.Where(role => role.IsActive).ToList();
        var roleIds = roles.Select(role => role.Id).ToList();

        var version = await feed.VersionAsync(userId, [.. held.Select(role => role.Id)], cancellationToken);

        // Sessions ended long enough ago that none of their access tokens can still be valid no longer need to travel.
        var cutoff = now - settings.RevokedSessionMemory;
        var revoked = await db.UserSessions.AsNoTracking()
            .Where(session => session.UserId == userId && session.RevokedAt != null && session.RevokedAt > cutoff)
            .Select(session => session.Id)
            .ToListAsync(cancellationToken);

        // The account may act at all only if it is active and a real person's. Otherwise nothing is allowed, whatever the roles say.
        var mayAct = user.IsActive && !user.IsSystem;
        IReadOnlyList<string> permissions = [];

        if (mayAct)
        {
            var nodes = await LoadNodesAsync(cancellationToken);

            var catalog = await (
                from entry in db.PermissionEntries
                join action in db.PermissionActions on entry.ActionId equals action.Id
                select new CatalogPermissionInfo(entry.PageNodeId, action.Code, entry.Code, entry.IsActive)).ToListAsync(cancellationToken);

            var roleGrants = await LoadRoleGrantsAsync(roleIds, cancellationToken);
            var userRules = await LoadUserRulesAsync(userId, cancellationToken);

            permissions = PermissionEvaluator.Evaluate(new PermissionCatalogView(nodes, catalog), roleGrants, userRules).AllowedCodes;
        }

        // Where the person may work. Nothing at all for an account that may not act: whatever it was assigned, every request of it is refused first.
        var scope = mayAct ? await LoadScopeAsync(user, cancellationToken) : OrgScope.None;

        return new SecuritySnapshot(user.Id, user.Username, user.DisplayName, mayAct, user.MustChangePassword, version, permissions, revoked) { Scope = scope, RoleIds = mayAct ? [.. roleIds.Order()] : [] };
    }

    /// <summary>
    /// Which of these nodes the person may view, as <c>&lt;node code&gt;.view</c>, decided by the same evaluator as if each were a page. For the menu only: a module
    /// that has no page yet has no permission of its own in the snapshot. The caller has already found that the account may act.
    /// </summary>
    public async Task<IReadOnlyList<string>> ViewableAsync(long userId, IReadOnlyCollection<long> nodeIds, CancellationToken cancellationToken)
    {
        if (nodeIds.Count == 0)
        {
            return [];
        }

        var roleIds = await (
            from assignment in db.UserRoles
            join role in db.Roles on assignment.RoleId equals role.Id
            where assignment.UserId == userId && role.IsActive
            select role.Id).ToListAsync(cancellationToken);

        var nodes = await LoadNodesAsync(cancellationToken);
        var asked = nodes
            .Where(node => nodeIds.Contains(node.Id))
            .Select(node => new CatalogPermissionInfo(node.Id, PermissionActions.View, $"{node.Code}.{PermissionActions.View}", IsActive: true));

        var roleGrants = await LoadRoleGrantsAsync(roleIds, cancellationToken);
        var userRules = await LoadUserRulesAsync(userId, cancellationToken);

        return PermissionEvaluator.Evaluate(new PermissionCatalogView(nodes, asked), roleGrants, userRules).AllowedCodes;
    }

    private Task<List<CatalogNodeInfo>> LoadNodesAsync(CancellationToken cancellationToken) =>
        db.PermissionNodes.AsNoTracking()
            .Select(node => new CatalogNodeInfo(node.Id, node.ParentId, node.Type, node.Code, node.IsActive))
            .ToListAsync(cancellationToken);

    private Task<List<RoleGrantInfo>> LoadRoleGrantsAsync(List<long> roleIds, CancellationToken cancellationToken) =>
        (from grant in db.RoleGrants
         join role in db.Roles on grant.RoleId equals role.Id
         join action in db.PermissionActions on grant.ActionId equals action.Id
         where roleIds.Contains(grant.RoleId)
         select new RoleGrantInfo(role.Code, grant.NodeId, action.Code)).ToListAsync(cancellationToken);

    private Task<List<UserRuleInfo>> LoadUserRulesAsync(long userId, CancellationToken cancellationToken) =>
        (from rule in db.UserPermissionRules
         join action in db.PermissionActions on rule.ActionId equals action.Id
         where rule.UserId == userId
         select new UserRuleInfo(rule.NodeId, action.Code, rule.Effect)).ToListAsync(cancellationToken);

    /// <summary>The companies and branches the person may use: their access rows (or every company, for someone who has all of them) against Identity's copies.</summary>
    private async Task<OrgScope> LoadScopeAsync(User user, CancellationToken cancellationToken)
    {
        var access = user.HasAllCompaniesAccess
            ? []
            : await db.UserOrgAccess.AsNoTracking()
                .Where(row => row.UserId == user.Id)
                .Select(row => new ScopeAccess(row.OrgCompanyId, row.OrgBranchId))
                .ToListAsync(cancellationToken);

        var companyIds = access.Select(row => row.CompanyId).Distinct().ToList();

        // A person with everything needs every copy; anyone else only the companies they have a row for.
        var companies = user.HasAllCompaniesAccess
            ? await db.OrgCompanies.AsNoTracking().Select(company => new ScopeCompany(company.Id, company.IsActive, company.IsSourceDeleted)).ToListAsync(cancellationToken)
            : await db.OrgCompanies.AsNoTracking().Where(company => companyIds.Contains(company.Id)).Select(company => new ScopeCompany(company.Id, company.IsActive, company.IsSourceDeleted)).ToListAsync(cancellationToken);

        var branches = user.HasAllCompaniesAccess
            ? await db.OrgBranches.AsNoTracking().Select(branch => new ScopeBranch(branch.Id, branch.OrgCompanyId, branch.IsActive, branch.IsSourceDeleted)).ToListAsync(cancellationToken)
            : await db.OrgBranches.AsNoTracking().Where(branch => companyIds.Contains(branch.OrgCompanyId)).Select(branch => new ScopeBranch(branch.Id, branch.OrgCompanyId, branch.IsActive, branch.IsSourceDeleted)).ToListAsync(cancellationToken);

        return OrgScopeBuilder.Build(new ScopeUser(user.HasAllCompaniesAccess, user.DefaultCompanyId, user.DefaultBranchId), companies, branches, access);
    }
}

/// <summary>A user's security snapshot, for the other services (internal endpoint).</summary>
public sealed record GetSecuritySnapshotQuery(long UserId) : IQuery<SecuritySnapshot>;

internal sealed class GetSecuritySnapshotHandler(SecuritySnapshotBuilder builder) : IHandler<GetSecuritySnapshotQuery, SecuritySnapshot>
{
    public async Task<Result<SecuritySnapshot>> HandleAsync(GetSecuritySnapshotQuery request, CancellationToken cancellationToken)
    {
        var snapshot = await builder.BuildAsync(request.UserId, cancellationToken);
        return snapshot is null ? Error.NotFound("user.not_found", "There is no such user.") : snapshot;
    }
}

/// <summary>What changed since a cursor, for the other services' pollers (internal endpoint).</summary>
public sealed record GetAuthzChangesQuery(long? After) : IQuery<AuthzChanges>;

internal sealed class GetAuthzChangesHandler(IAuthzChangeFeed feed) : IHandler<GetAuthzChangesQuery, AuthzChanges>
{
    public async Task<Result<AuthzChanges>> HandleAsync(GetAuthzChangesQuery request, CancellationToken cancellationToken) =>
        await feed.ReadAsync(request.After, cancellationToken);
}

/// <summary>The signed-in user's own permissions and the version of them, for the application's menus and buttons.</summary>
public sealed record MyPermissions(long Version, IReadOnlyList<string> Permissions);

public sealed record GetMyPermissionsQuery : IQuery<MyPermissions>;

internal sealed class GetMyPermissionsHandler(SecuritySnapshotBuilder builder, ICurrentUser currentUser) : IHandler<GetMyPermissionsQuery, MyPermissions>
{
    public async Task<Result<MyPermissions>> HandleAsync(GetMyPermissionsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.not_signed_in", "You are not signed in.");
        }

        var snapshot = await builder.BuildAsync(userId, cancellationToken);
        return snapshot is null
            ? Error.Unauthorized("auth.not_signed_in", "You are not signed in.")
            : new MyPermissions(snapshot.Version, snapshot.Permissions);
    }
}
