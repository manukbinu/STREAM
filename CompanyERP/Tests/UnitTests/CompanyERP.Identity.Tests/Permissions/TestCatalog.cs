using CompanyERP.Contracts.Authorization;
using CompanyERP.Contracts.Security;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Domain.Authorization.Evaluation;

namespace CompanyERP.Identity.Tests.Permissions;

/// <summary>
/// The real catalog of the real manifests, as the permission rules read it, with ids made up for the test. Built the way the migrator writes the catalog, so a rule is
/// tested against the tree the platform really has; one that is switched off, or a page that is added, is a change of this value.
/// </summary>
internal sealed class TestCatalog
{
    private readonly List<CatalogNodeRow> _nodes;
    private readonly List<CatalogPermissionInfo> _permissions;

    private TestCatalog(List<CatalogNodeRow> nodes, List<CatalogPermissionInfo> permissions)
    {
        _nodes = nodes;
        _permissions = permissions;
        Index = new PermissionCatalogIndex(nodes, permissions, Actions());
    }

    public PermissionCatalogIndex Index { get; }

    public static TestCatalog Real() => Of(PermissionManifests.All);

    public static TestCatalog Of(IEnumerable<PermissionManifest> manifests)
    {
        var nodes = new List<CatalogNodeRow>();
        var permissions = new List<CatalogPermissionInfo>();
        var ids = new Dictionary<string, long>();
        long next = 1;

        foreach (var (manifest, position) in manifests.Select((manifest, position) => (manifest, position)))
        {
            foreach (var node in manifest.Nodes())
            {
                var id = next++;
                ids[node.Code] = id;
                nodes.Add(new CatalogNodeRow(id, node.ParentCode is null ? null : ids[node.ParentCode], ToType(node.Type), node.Code, node.Name, node.ParentCode is null ? position : node.SortOrder, true));

                if (node.Type == ManifestNodeType.Page)
                {
                    permissions.AddRange(node.Actions.Select(action => new CatalogPermissionInfo(id, action, $"{node.Code}.{action}", true)));
                }
            }
        }

        return new TestCatalog(nodes, permissions);
    }

    public long Id(string code) => Index.Find(code)?.Id ?? throw new InvalidOperationException($"No node {code}.");

    /// <summary>The same catalog with the node switched off (and so everything beneath it).</summary>
    public TestCatalog WithNodeOff(string code) =>
        new([.. _nodes.Select(node => node.Code == code ? node with { IsActive = false } : node)], _permissions);

    /// <summary>The same catalog with one permission switched off.</summary>
    public TestCatalog WithPermissionOff(string permissionCode) =>
        new(_nodes, [.. _permissions.Select(permission => permission.Code == permissionCode ? permission with { IsActive = false } : permission)]);

    /// <summary>The same catalog with a page added to a menu, the way a module's next version adds one.</summary>
    public TestCatalog WithPage(string menuCode, string key, string name, params string[] actions)
    {
        var id = _nodes.Max(node => node.Id) + 1;
        var menu = Index.Find(menuCode)!;
        var code = $"{menuCode}.{key}";
        var siblings = _nodes.Count(node => node.ParentId == menu.Id);

        return new(
            [.. _nodes, new CatalogNodeRow(id, menu.Id, NodeType.Page, code, name, siblings, true)],
            [.. _permissions, .. actions.Select(action => new CatalogPermissionInfo(id, action, $"{code}.{action}", true))]);
    }

    /// <summary>The flat codes of every permission of the catalog (what the platform would call "everything").</summary>
    public string[] Everything() => [.. _permissions.Select(permission => permission.Code).Order(StringComparer.Ordinal)];

    public string[] EverythingIn(string nodeCode) =>
        [.. _permissions.Where(permission => permission.Code.StartsWith(nodeCode + ".", StringComparison.Ordinal)).Select(permission => permission.Code).Order(StringComparer.Ordinal)];

    public RoleGrantInfo RoleGrant(string role, string nodeCode, string action) => new(role, Id(nodeCode), action);

    public UserRuleInfo Rule(string nodeCode, string action, PermissionEffect effect, string? reason = null) => new(Id(nodeCode), action, effect, reason);

    public EffectivePermissions Evaluate(IEnumerable<RoleGrantInfo>? roleGrants = null, IEnumerable<UserRuleInfo>? rules = null) =>
        PermissionEvaluator.Evaluate(Index.View, [.. roleGrants ?? []], [.. rules ?? []]);

    /// <summary>A caller who holds exactly these permissions (user id 1000 unless said otherwise).</summary>
    public static SecuritySnapshot Caller(IEnumerable<string> permissions, long userId = 1000) =>
        new(userId, "caller", "Caller", true, false, 1, [.. permissions.Order(StringComparer.Ordinal)], []);

    private static List<CatalogActionRow> Actions() =>
        [.. PermissionActions.Definitions.Select((definition, index) => new CatalogActionRow(definition.Code, definition.Name, (index + 1) * 10))];

    private static NodeType ToType(ManifestNodeType type) => type switch
    {
        ManifestNodeType.Module => NodeType.Module,
        ManifestNodeType.Section => NodeType.Section,
        ManifestNodeType.Menu => NodeType.Menu,
        _ => NodeType.Page,
    };
}
