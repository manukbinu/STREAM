using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CompanyERP.Identity.Infrastructure.Persistence;

/// <summary>Where the first administrator comes from. Read by the migrator only; the password is a secret and is never in a committed file.</summary>
public sealed class BootstrapOptions
{
    public const string SectionName = "Bootstrap";

    public string AdminUsername { get; set; } = "admin";

    public string AdminDisplayName { get; set; } = "Administrator";

    public string? AdminEmail { get; set; }

    /// <summary>The initial password. The account is created with it only once, and must change it at its first sign-in.</summary>
    public string? AdminPassword { get; set; }
}

/// <summary>
/// The data a fresh Identity database needs before anyone can sign in: the catalog of permissions (from the modules' manifests), the System
/// Administrator role, and the first administrator. Everything here is idempotent: running it again changes only what has drifted.
/// </summary>
public static partial class IdentitySeed
{
    /// <summary>
    /// Writes the modules' manifests into the catalog by code: new nodes and permissions are added, existing ones are updated in place, and
    /// anything that has disappeared from every manifest is switched off, never deleted (a switched-off node allows nothing beneath it).
    /// What the navigation shows (name, icon, route, order, whether the page is personal) is rewritten on every run, existing rows included, so
    /// the manifest stays the one place it is changed. A module's order is its position in <paramref name="manifests"/>.
    /// </summary>
    public static async Task SyncCatalogAsync(IdentityDbContext db, IReadOnlyList<PermissionManifest> manifests, CancellationToken cancellationToken = default)
    {
        var actions = await db.PermissionActions.ToDictionaryAsync(action => action.Code, cancellationToken);
        var actionOrder = 0;
        foreach (var (code, name) in PermissionActions.Definitions)
        {
            actionOrder += 10;
            if (actions.TryGetValue(code, out var existing))
            {
                existing.Update(name, actionOrder);
            }
            else
            {
                var action = PermissionAction.Create(code, name, actionOrder);
                db.PermissionActions.Add(action);
                actions[code] = action;
            }
        }

        var existingNodes = await db.PermissionNodes.ToDictionaryAsync(node => node.Code, cancellationToken);
        var nodesByCode = new Dictionary<string, PermissionNode>(StringComparer.Ordinal);
        var wantedPermissions = new HashSet<string>(StringComparer.Ordinal);
        var permissionPlan = new List<(PermissionNode Page, string ActionCode, string Code)>();

        var nodes = manifests.SelectMany((manifest, position) => manifest.Nodes().Select(node => (Node: node, Position: position)));
        foreach (var (node, position) in nodes)
        {
            // Parents come before children, so the parent's id exists (the sequence hands out ids when an entity is added).
            long? parentId = node.ParentCode is null ? null : nodesByCode[node.ParentCode].Id;

            // A module has no siblings in its manifest, so its place among the modules is where the manifest stands in the list.
            var sortOrder = node.ParentCode is null ? position : node.SortOrder;

            PermissionNode entity;
            if (existingNodes.TryGetValue(node.Code, out var current))
            {
                current.Update(node.Name, parentId, node.Icon, node.Route, sortOrder, node.IsPersonal);
                entity = current;
            }
            else
            {
                entity = PermissionNode.Create(ToDomain(node.Type), node.Code, node.Name, parentId, node.Icon, node.Route, sortOrder, node.IsPersonal);
                db.PermissionNodes.Add(entity);
            }

            nodesByCode[node.Code] = entity;

            if (node.Type == ManifestNodeType.Page)
            {
                foreach (var action in node.Actions)
                {
                    permissionPlan.Add((entity, action, $"{node.Code}.{action}"));
                }
            }
        }

        foreach (var gone in existingNodes.Values.Where(node => !nodesByCode.ContainsKey(node.Code)))
        {
            gone.Deactivate();
        }

        var existingPermissions = await db.PermissionEntries.ToDictionaryAsync(entry => entry.Code, cancellationToken);
        foreach (var (page, actionCode, code) in permissionPlan)
        {
            wantedPermissions.Add(code);
            if (existingPermissions.TryGetValue(code, out var entry))
            {
                entry.Activate();
            }
            else
            {
                db.PermissionEntries.Add(PermissionEntry.Create(page.Id, actions[actionCode].Id, code));
            }
        }

        foreach (var gone in existingPermissions.Values.Where(entry => !wantedPermissions.Contains(entry.Code)))
        {
            gone.Deactivate();
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The System Administrator role, granted every action on every module that is in the catalog. New modules are covered the next time this runs.</summary>
    public static async Task SeedSystemAdministratorRoleAsync(IdentityDbContext db, CancellationToken cancellationToken = default)
    {
        var role = await db.Roles.FirstOrDefaultAsync(candidate => candidate.Code == SystemRoles.SystemAdministrator, cancellationToken);
        if (role is null)
        {
            role = Role.Create(SystemRoles.SystemAdministrator, "System Administrator", "Every action on every module. Part of the platform: it cannot be changed or removed.", isSystem: true);
            db.Roles.Add(role);
        }

        var allActions = await db.PermissionActions.SingleAsync(action => action.Code == ActionCodes.All, cancellationToken);
        var modules = await db.PermissionNodes.Where(node => node.Type == NodeType.Module && node.IsActive).ToListAsync(cancellationToken);
        var granted = await db.RoleGrants.Where(grant => grant.RoleId == role.Id).Select(grant => grant.NodeId).ToListAsync(cancellationToken);

        foreach (var module in modules.Where(module => !granted.Contains(module.Id)))
        {
            db.RoleGrants.Add(RoleGrant.Create(role.Id, module.Id, allActions.Id));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Creates the first administrator, once: only if nobody but the system identity exists (a deleted user counts as someone) and a password
    /// has been supplied. The account holds the System Administrator role, may use every company (however many there will be), and must change its
    /// password at first sign-in. An administrator that already exists is not otherwise touched, except that one made before companies existed is given
    /// access to every company the first time this runs afterwards: the account named in <c>Bootstrap:AdminUsername</c>, if it holds the System
    /// Administrator role. Running it again changes nothing.
    /// </summary>
    public static async Task SeedAdministratorAsync(
        IdentityDbContext db,
        IPasswordService passwords,
        AuthSettings settings,
        BootstrapOptions options,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var key = User.Normalize(options.AdminUsername);
        var existing = await db.Users.FirstOrDefaultAsync(user => user.NormalizedUsername == key && !user.IsSystem, cancellationToken);
        if (existing is not null)
        {
            var holdsTheRole = await (
                from assignment in db.UserRoles
                join held in db.Roles on assignment.RoleId equals held.Id
                where assignment.UserId == existing.Id && held.Code == SystemRoles.SystemAdministrator
                select assignment.Id).AnyAsync(cancellationToken);

            if (holdsTheRole && !existing.HasAllCompaniesAccess)
            {
                existing.GrantAllCompaniesAccess();
                await db.SaveChangesAsync(cancellationToken);
                LogAllCompaniesGranted(logger, existing.Username);
            }

            return;
        }

        if (await db.Users.IncludeDeleted().AnyAsync(user => !user.IsSystem, cancellationToken))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(options.AdminPassword))
        {
            LogNoAdministrator(logger);
            return;
        }

        var problems = PasswordRules.Problems(options.AdminPassword, options.AdminUsername, settings);
        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"Bootstrap:AdminPassword does not meet the password policy: {string.Join(' ', problems)}");
        }

        var administrator = NewAdministrator(options, passwords.Hash(options.AdminPassword));
        db.Users.Add(administrator);

        var role = await db.Roles.SingleAsync(candidate => candidate.Code == SystemRoles.SystemAdministrator, cancellationToken);
        db.UserRoles.Add(UserRole.Create(administrator.Id, role.Id));

        await db.SaveChangesAsync(cancellationToken);
        LogAdministratorCreated(logger, administrator.Username);
    }

    /// <summary>The initial administrator as they are made: they must choose their own password, and they may use every company, however many there will be.</summary>
    internal static User NewAdministrator(BootstrapOptions options, string passwordHash)
    {
        var administrator = User.Create(options.AdminUsername, options.AdminDisplayName, options.AdminEmail, passwordHash, mustChangePassword: true);
        administrator.GrantAllCompaniesAccess();
        return administrator;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Gave the initial administrator '{Username}' access to every company.")]
    private static partial void LogAllCompaniesGranted(ILogger logger, string username);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No initial administrator was created because Bootstrap:AdminPassword is not set. In Development run scripts/db/setup-local.sh.")]
    private static partial void LogNoAdministrator(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Created the initial administrator '{Username}'; the password must be changed at first sign-in.")]
    private static partial void LogAdministratorCreated(ILogger logger, string username);

    private static NodeType ToDomain(ManifestNodeType type) => type switch
    {
        ManifestNodeType.Module => NodeType.Module,
        ManifestNodeType.Section => NodeType.Section,
        ManifestNodeType.Menu => NodeType.Menu,
        _ => NodeType.Page,
    };
}
