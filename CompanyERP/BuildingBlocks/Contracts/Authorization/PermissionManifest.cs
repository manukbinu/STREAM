namespace CompanyERP.Contracts.Authorization;

/// <summary>The built-in actions. Actions are data, so a module can add its own; these are the ones every module starts with.</summary>
public static class PermissionActions
{
    /// <summary>A grant or denial that covers every action, present and future. Understood by the engine itself.</summary>
    public const string All = "all";

    public const string View = "view";
    public const string Create = "create";
    public const string Edit = "edit";
    public const string Delete = "delete";
    public const string Restore = "restore";
    public const string Approve = "approve";
    public const string Reject = "reject";
    public const string Export = "export";
    public const string Print = "print";
    public const string Import = "import";

    /// <summary>The actions, in the order they are offered, with their display names. The migrator writes these into the catalog.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> Definitions =
    [
        (View, "View"),
        (Create, "Create"),
        (Edit, "Edit"),
        (Delete, "Delete"),
        (Restore, "Restore"),
        (Approve, "Approve"),
        (Reject, "Reject"),
        (Export, "Export"),
        (Print, "Print"),
        (Import, "Import"),
        (All, "All actions"),
    ];

    /// <summary>The usual set for a page that manages records.</summary>
    public static readonly IReadOnlyList<string> Records = [View, Create, Edit, Delete, Restore, Export, Print];

    /// <summary>For a page that only shows and changes settings.</summary>
    public static readonly IReadOnlyList<string> Settings = [View, Edit];

    /// <summary>For a page that only reports.</summary>
    public static readonly IReadOnlyList<string> Reports = [View, Export, Print];
}

public enum ManifestNodeType
{
    Module = 0,
    Section = 1,
    Menu = 2,
    Page = 3,
}

/// <summary>
/// One node of a module's permission tree as its author writes it: a key (not a full code), a name, and either children or, for a page,
/// the actions that make sense on it. Full codes are composed from the keys, so a code can never disagree with where its node sits.
/// </summary>
public sealed record NodeSpec(
    ManifestNodeType Type,
    string Key,
    string Name,
    IReadOnlyList<NodeSpec> Children,
    IReadOnlyList<string> Actions,
    string? Icon = null,
    string? Route = null);

/// <summary>A node with its composed code and its place in the tree, ready to be written into the catalog.</summary>
public sealed record ManifestNode(
    string Code,
    string? ParentCode,
    ManifestNodeType Type,
    string Name,
    string? Icon,
    string? Route,
    int SortOrder,
    IReadOnlyList<string> Actions);

/// <summary>
/// A module's permissions, described once. Adding a module means adding a manifest; nothing in the authorization engine changes. The migrator
/// upserts manifests into the catalog by code and deactivates what disappears; it never deletes.
/// </summary>
/// <param name="Root">The module node. A business module has the sections Basic, Activity, Report and Settings; a system module lists its menus directly.</param>
public sealed record PermissionManifest(NodeSpec Root)
{
    public string ModuleCode => Root.Key;

    /// <summary>Every node, parents before children, with composed codes and sort orders.</summary>
    public IReadOnlyList<ManifestNode> Nodes()
    {
        var nodes = new List<ManifestNode>();
        Walk(Root, parentCode: null, order: 0, nodes);
        return nodes;
    }

    /// <summary>The flat permission codes of every page: the page code, a dot and the action.</summary>
    public IReadOnlyList<string> PermissionCodes() =>
        [.. Nodes().Where(node => node.Type == ManifestNodeType.Page).SelectMany(node => node.Actions.Select(action => $"{node.Code}.{action}"))];

    private static void Walk(NodeSpec spec, string? parentCode, int order, List<ManifestNode> output)
    {
        var code = parentCode is null ? spec.Key : $"{parentCode}.{spec.Key}";
        output.Add(new ManifestNode(code, parentCode, spec.Type, spec.Name, spec.Icon, spec.Route, order, spec.Actions));

        for (var index = 0; index < spec.Children.Count; index++)
        {
            Walk(spec.Children[index], code, index, output);
        }
    }
}

/// <summary>Short ways to write a manifest.</summary>
public static class Node
{
    public static NodeSpec Module(string key, string name, params NodeSpec[] children) =>
        new(ManifestNodeType.Module, key, name, children, []);

    public static NodeSpec Section(string key, string name, params NodeSpec[] children) =>
        new(ManifestNodeType.Section, key, name, children, []);

    public static NodeSpec Menu(string key, string name, params NodeSpec[] children) =>
        new(ManifestNodeType.Menu, key, name, children, []);

    public static NodeSpec Page(string key, string name, IReadOnlyList<string> actions) =>
        new(ManifestNodeType.Page, key, name, [], actions);
}
