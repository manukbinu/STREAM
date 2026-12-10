using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;

namespace CompanyERP.Identity.Application.Permissions;

/// <summary>A node of the permission catalog as the permission screens see it: where it stands, what it is called, and whether it is switched on.</summary>
public sealed record CatalogNodeRow(long Id, long? ParentId, NodeType Type, string Code, string Name, int SortOrder, bool IsActive);

/// <summary>An action of the catalog (view, create, ..., and the built-in "all"), with the order it is offered in.</summary>
public sealed record CatalogActionRow(string Code, string Name, int SortOrder);

/// <summary>
/// The permission catalog worked out once for the rules that depend on it: which node is what, which nodes are really switched on, and which actions are valid on each.
/// A pure value built from rows, so every rule that uses it is tested without a database.
///
/// <list type="bullet">
/// <item>A node is <b>live</b> when it and every node above it is switched on: a switched-off node switches off everything beneath it (the evaluator says so too).</item>
/// <item>An action is <b>valid on a node</b> when some live page beneath it (or the node itself, for a page) has a switched-on permission for it, or when it is the
/// built-in "all", which every live node offers: granting "all" on a section that holds no page yet still covers the pages it will hold.</item>
/// <item>The nodes are listed in the order of the menu: the business modules first, then the system ones, each in its sort order, and inside a node its children in theirs.</item>
/// </list>
/// </summary>
public sealed class PermissionCatalogIndex
{
    private readonly Dictionary<long, CatalogNodeRow> _byId;
    private readonly Dictionary<string, CatalogNodeRow> _byCode;
    private readonly Dictionary<long, bool> _live = [];
    private readonly Dictionary<long, HashSet<string>> _validActions = [];
    private readonly Dictionary<long, HashSet<string>> _everyAction = [];
    private readonly Dictionary<long, int> _position = [];
    private readonly Dictionary<string, int> _actionOrder;
    private readonly Dictionary<string, (long PageNodeId, string ActionCode)> _entries;

    public PermissionCatalogIndex(IEnumerable<CatalogNodeRow> nodes, IEnumerable<CatalogPermissionInfo> permissions, IEnumerable<CatalogActionRow> actions)
    {
        var nodeList = nodes.ToList();
        _byId = nodeList.ToDictionary(node => node.Id);
        _byCode = nodeList.ToDictionary(node => node.Code, StringComparer.Ordinal);

        var permissionList = permissions.ToList();
        View = new PermissionCatalogView(nodeList.Select(node => new CatalogNodeInfo(node.Id, node.ParentId, node.Type, node.Code, node.IsActive)), permissionList);

        Actions = [.. actions.OrderBy(action => action.SortOrder).ThenBy(action => action.Code, StringComparer.Ordinal)];
        _actionOrder = Actions.Select((action, index) => (action.Code, index)).ToDictionary(pair => pair.Code, pair => pair.index, StringComparer.Ordinal);
        _entries = permissionList.ToDictionary(permission => permission.Code, permission => (permission.PageNodeId, permission.ActionCode), StringComparer.Ordinal);

        foreach (var node in nodeList)
        {
            var chain = View.ChainOf(node.Id);
            _live[node.Id] = chain.Count > 0 && chain.All(candidate => candidate.IsActive);
        }

        foreach (var permission in permissionList)
        {
            var chain = View.ChainOf(permission.PageNodeId);
            var live = permission.IsActive && chain.Count > 0 && chain.All(candidate => candidate.IsActive);

            foreach (var node in chain)
            {
                Add(_everyAction, node.Id, permission.ActionCode);
                if (live)
                {
                    Add(_validActions, node.Id, permission.ActionCode);
                }
            }
        }

        NodesInMenuOrder = [.. WalkInMenuOrder(nodeList)];
        for (var index = 0; index < NodesInMenuOrder.Count; index++)
        {
            _position[NodesInMenuOrder[index].Id] = index;
        }
    }

    /// <summary>The catalog in the form the evaluator takes: every node, switched on or not, and every permission.</summary>
    public PermissionCatalogView View { get; }

    /// <summary>The actions in the order they are offered, the built-in "all" included.</summary>
    public IReadOnlyList<CatalogActionRow> Actions { get; }

    /// <summary>Every node reachable from a module, parents before their children, in the order of the menu.</summary>
    public IReadOnlyList<CatalogNodeRow> NodesInMenuOrder { get; }

    public CatalogNodeRow? Find(string code) => _byCode.GetValueOrDefault(code);

    public CatalogNodeRow? Find(long id) => _byId.GetValueOrDefault(id);

    /// <summary>The node, and every node above it, is switched on: a grant or a denial written on it can have an effect.</summary>
    public bool IsLive(long nodeId) => _live.GetValueOrDefault(nodeId);

    /// <summary>
    /// The actions that mean something on the node: those of the live pages beneath it, and the built-in "all". Nothing for a node that is not live, because nothing
    /// can be granted on it.
    /// </summary>
    public IReadOnlySet<string> ActionsOn(long nodeId)
    {
        if (!IsLive(nodeId))
        {
            return EmptyActions;
        }

        var valid = _validActions.GetValueOrDefault(nodeId);
        return valid is null ? AllOnly : new HashSet<string>(valid) { ActionCodes.All };
    }

    /// <summary>Whether the action is valid on the node (see <see cref="ActionsOn"/>).</summary>
    public bool IsValid(long nodeId, string actionCode) => IsLive(nodeId) && (actionCode == ActionCodes.All || (_validActions.GetValueOrDefault(nodeId)?.Contains(actionCode) ?? false));

    /// <summary>The actions of every permission beneath the node, switched on or not, and the built-in "all": what a list that includes what is switched off shows.</summary>
    public IReadOnlySet<string> EveryActionOn(long nodeId)
    {
        var every = _everyAction.GetValueOrDefault(nodeId);
        return every is null ? AllOnly : new HashSet<string>(every) { ActionCodes.All };
    }

    /// <summary>The place of the node among all of them in the order of the menu (a node that is not reachable from a module sorts last).</summary>
    public int PositionOf(long nodeId) => _position.GetValueOrDefault(nodeId, int.MaxValue);

    /// <summary>The place of the action in the order it is offered (an unknown one sorts last).</summary>
    public int OrderOf(string actionCode) => _actionOrder.GetValueOrDefault(actionCode, int.MaxValue);

    /// <summary>The page and the action a flat permission code stands for, or null for a code that is not in the catalog.</summary>
    public (CatalogNodeRow Page, string ActionCode)? Resolve(string permissionCode) =>
        _entries.TryGetValue(permissionCode, out var entry) && _byId.TryGetValue(entry.PageNodeId, out var page) ? (page, entry.ActionCode) : null;

    private static readonly IReadOnlySet<string> EmptyActions = new HashSet<string>(StringComparer.Ordinal);

    private static readonly IReadOnlySet<string> AllOnly = new HashSet<string>(StringComparer.Ordinal) { ActionCodes.All };

    private static void Add(Dictionary<long, HashSet<string>> map, long nodeId, string action)
    {
        if (!map.TryGetValue(nodeId, out var actions))
        {
            map[nodeId] = actions = new HashSet<string>(StringComparer.Ordinal);
        }

        actions.Add(action);
    }

    /// <summary>The menu's order: business modules (made of sections) before system modules, then sort order, then code; children by sort order and code.</summary>
    private static IEnumerable<CatalogNodeRow> WalkInMenuOrder(List<CatalogNodeRow> nodes)
    {
        var children = nodes.Where(node => node.ParentId is not null).ToLookup(node => node.ParentId!.Value);

        IEnumerable<CatalogNodeRow> Walk(CatalogNodeRow node)
        {
            yield return node;
            foreach (var child in children[node.Id].OrderBy(child => child.SortOrder).ThenBy(child => child.Code, StringComparer.Ordinal))
            {
                foreach (var below in Walk(child))
                {
                    yield return below;
                }
            }
        }

        var modules = nodes
            .Where(node => node.ParentId is null && node.Type == NodeType.Module)
            .OrderBy(module => children[module.Id].Any(child => child.Type == NodeType.Section) ? 0 : 1)
            .ThenBy(module => module.SortOrder)
            .ThenBy(module => module.Code, StringComparer.Ordinal);

        return modules.SelectMany(Walk);
    }
}
