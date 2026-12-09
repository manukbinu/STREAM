namespace CompanyERP.Identity.Domain.Authorization.Evaluation;

/// <summary>A node of the catalog as the evaluator sees it: just what decides access.</summary>
public sealed record CatalogNodeInfo(long Id, long? ParentId, NodeType Type, string Code, bool IsActive);

/// <summary>A valid pair of a page and an action, with the flat code that endpoints check.</summary>
public sealed record CatalogPermissionInfo(long PageNodeId, string ActionCode, string Code, bool IsActive);

/// <summary>A grant by an <i>active</i> role. Grants of inactive roles are filtered out before the evaluator sees them.</summary>
public sealed record RoleGrantInfo(string RoleCode, long NodeId, string ActionCode);

/// <summary>A grant or denial given to one user directly.</summary>
public sealed record UserRuleInfo(long NodeId, string ActionCode, PermissionEffect Effect);

/// <summary>What decided a permission.</summary>
public enum DecisionSource
{
    /// <summary>An explicit denial on the user, at some level of the page's ancestry. Beats everything.</summary>
    UserDeny = 0,

    /// <summary>An explicit grant on the user.</summary>
    UserGrant = 1,

    /// <summary>A grant by at least one of the user's active roles.</summary>
    RoleGrant = 2,

    /// <summary>Nothing grants it: denied by default.</summary>
    NoGrant = 3,

    /// <summary>The page, one of its ancestors, or the permission itself is switched off in the catalog.</summary>
    Disabled = 4,
}

/// <summary>
/// The outcome for one permission, with the reason: what the administration screens show beside it, and what enforcement acts on, from the same
/// computation, so the two cannot disagree.
/// </summary>
/// <param name="Code">The flat code, for example <c>administration.basic.companies.company.create</c>.</param>
/// <param name="SourceNodeCode">The node the deciding rule was written on (a module, a menu, the page itself...); null for no grant.</param>
/// <param name="SourceLevel">That node's level.</param>
/// <param name="Roles">For a role grant, the roles that grant it; otherwise empty.</param>
public sealed record PermissionDecision(
    string Code,
    bool Allowed,
    DecisionSource Source,
    string? SourceNodeCode,
    NodeType? SourceLevel,
    IReadOnlyList<string> Roles);

public sealed class EffectivePermissions(IReadOnlyList<PermissionDecision> decisions)
{
    public IReadOnlyList<PermissionDecision> Decisions { get; } = decisions;

    /// <summary>The flat codes the user may use, sorted. This is what a security snapshot carries.</summary>
    public IReadOnlyList<string> AllowedCodes { get; } = [.. decisions.Where(decision => decision.Allowed).Select(decision => decision.Code).Order(StringComparer.Ordinal)];
}

/// <summary>The permission tree, with each page's chain of ancestors worked out once.</summary>
public sealed class PermissionCatalogView
{
    private const int MaxDepth = 16;

    private readonly Dictionary<long, CatalogNodeInfo> _nodes;

    public PermissionCatalogView(IEnumerable<CatalogNodeInfo> nodes, IEnumerable<CatalogPermissionInfo> permissions)
    {
        _nodes = nodes.ToDictionary(node => node.Id);
        Permissions = [.. permissions];
    }

    public IReadOnlyList<CatalogPermissionInfo> Permissions { get; }

    /// <summary>The node and its ancestors, the node itself first, the module last. Empty if the node is unknown.</summary>
    public IReadOnlyList<CatalogNodeInfo> ChainOf(long nodeId)
    {
        var chain = new List<CatalogNodeInfo>();
        var current = nodeId;

        while (_nodes.TryGetValue(current, out var node) && chain.Count < MaxDepth)
        {
            chain.Add(node);
            if (node.ParentId is not { } parent)
            {
                break;
            }

            current = parent;
        }

        return chain;
    }
}

/// <summary>
/// The one place that decides whether someone may do something. A pure function of the catalog, the user's roles' grants and the user's own
/// rules, so it is tested exhaustively and used for everything.
///
/// For a permission (a page and an action), over the page and all of its ancestors up to the module:
/// <list type="number">
/// <item>an explicit user denial, for that action or for all actions, at any level: <b>denied</b>;</item>
/// <item>otherwise an explicit user grant at any level: <b>allowed</b>;</item>
/// <item>otherwise a grant from any active role at any level: <b>allowed</b>;</item>
/// <item>otherwise: <b>denied</b>.</item>
/// </list>
/// A grant or denial on a module covers every section, menu and page beneath it, including pages added later. A node that is switched off,
/// or beneath one that is, allows nothing whatever it is granted. There is no super-user bypass: the System Administrator role is simply
/// granted at every module.
///
/// What it does not decide is the separate gate of restrictions (session valid, account active, password change not pending, company and
/// branch in scope): those are checked on top, and nothing here can bypass them.
/// </summary>
public static class PermissionEvaluator
{
    public static EffectivePermissions Evaluate(
        PermissionCatalogView catalog,
        IReadOnlyCollection<RoleGrantInfo> roleGrants,
        IReadOnlyCollection<UserRuleInfo> userRules)
    {
        var decisions = new List<PermissionDecision>(catalog.Permissions.Count);

        foreach (var permission in catalog.Permissions.OrderBy(entry => entry.Code, StringComparer.Ordinal))
        {
            decisions.Add(Decide(catalog, permission, roleGrants, userRules));
        }

        return new EffectivePermissions(decisions);
    }

    private static PermissionDecision Decide(
        PermissionCatalogView catalog,
        CatalogPermissionInfo permission,
        IReadOnlyCollection<RoleGrantInfo> roleGrants,
        IReadOnlyCollection<UserRuleInfo> userRules)
    {
        var chain = catalog.ChainOf(permission.PageNodeId);

        if (!permission.IsActive || chain.Count == 0 || chain.Any(node => !node.IsActive))
        {
            return new PermissionDecision(permission.Code, false, DecisionSource.Disabled, null, null, []);
        }

        bool Covers(string grantedAction) => grantedAction == permission.ActionCode || grantedAction == ActionCodes.All;

        // The most specific node first, so the reason names the rule closest to the page.
        CatalogNodeInfo? Deepest(IEnumerable<long> nodeIds)
        {
            var ids = nodeIds.ToHashSet();
            return chain.FirstOrDefault(node => ids.Contains(node.Id));
        }

        var deny = Deepest(userRules.Where(rule => rule.Effect == PermissionEffect.Deny && Covers(rule.ActionCode)).Select(rule => rule.NodeId));
        if (deny is not null)
        {
            return new PermissionDecision(permission.Code, false, DecisionSource.UserDeny, deny.Code, deny.Type, []);
        }

        var grant = Deepest(userRules.Where(rule => rule.Effect == PermissionEffect.Grant && Covers(rule.ActionCode)).Select(rule => rule.NodeId));
        if (grant is not null)
        {
            return new PermissionDecision(permission.Code, true, DecisionSource.UserGrant, grant.Code, grant.Type, []);
        }

        var chainIds = chain.Select(node => node.Id).ToHashSet();
        var viaRoles = roleGrants.Where(roleGrant => chainIds.Contains(roleGrant.NodeId) && Covers(roleGrant.ActionCode)).ToList();
        if (viaRoles.Count > 0)
        {
            var node = Deepest(viaRoles.Select(roleGrant => roleGrant.NodeId))!;
            var roles = viaRoles.Select(roleGrant => roleGrant.RoleCode).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            return new PermissionDecision(permission.Code, true, DecisionSource.RoleGrant, node.Code, node.Type, roles);
        }

        return new PermissionDecision(permission.Code, false, DecisionSource.NoGrant, null, null, []);
    }
}
