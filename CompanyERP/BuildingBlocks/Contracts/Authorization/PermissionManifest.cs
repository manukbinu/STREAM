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

    /// <summary>Sending something out of the application to somebody outside it: an RFQ's enquiries to its suppliers.</summary>
    public const string Send = "send";

    /// <summary>Saying how something ended that was offered to a customer: a proposal that is finalised, or not accepted. Nothing about it can be changed afterwards.</summary>
    public const string Finalise = "finalise";

    // The life cycle of a financial year or period (Stage 5B). Each is a permission of its own, so reopening what is locked can be given to fewer people
    // than reopening what is only closed.
    public const string Open = "open";
    public const string Close = "close";
    public const string Lock = "lock";
    public const string Reopen = "reopen";
    public const string ReopenLocked = "reopen-locked";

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
        (Open, "Open"),
        (Close, "Close"),
        (Lock, "Lock"),
        (Reopen, "Reopen"),
        (ReopenLocked, "Reopen locked"),
        (Send, "Send"),
        (Finalise, "Finalise"),
        (All, "All actions"),
    ];

    /// <summary>The usual set for a page that manages records.</summary>
    public static readonly IReadOnlyList<string> Records = [View, Create, Edit, Delete, Restore, Export, Print];

    /// <summary>For a page that only shows and changes settings.</summary>
    public static readonly IReadOnlyList<string> Settings = [View, Edit];

    /// <summary>For a page that only reports.</summary>
    public static readonly IReadOnlyList<string> Reports = [View, Export, Print];

    /// <summary>For a page of records that have a life cycle (financial years and periods): the usual record actions without export and print, and the five of the life cycle.</summary>
    public static readonly IReadOnlyList<string> Financial = [View, Create, Edit, Delete, Restore, Open, Close, Lock, Reopen, ReopenLocked];

    /// <summary>For a page of records that are sent out as well as kept (the RFQ): the usual record actions, and who may send them.</summary>
    public static readonly IReadOnlyList<string> Sendable = [View, Create, Edit, Delete, Restore, Send, Export, Print];

    /// <summary>For a page of offers to customers (the proposal): the usual record actions, who may send them, who may say how they ended, and who may open them again after that.</summary>
    public static readonly IReadOnlyList<string> Offers = [View, Create, Edit, Delete, Restore, Send, Finalise, Reopen, Export, Print];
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
/// The navigation details are added with <see cref="NodeSpecExtensions.Icon"/> (module, section and menu), <see cref="NodeSpecExtensions.Route"/> (page)
/// and <see cref="NodeSpecExtensions.Personal"/>.
/// </summary>
/// <param name="Icon">The name of the icon the menu shows (a module, a section or a menu), such as <c>building-2</c>. Null for none.</param>
/// <param name="Route">Where the application takes the user: the path of a page, such as <c>/administration/companies</c>. Null for a node that is only a container.</param>
/// <param name="IsPersonal">
/// Open to every signed-in user, whatever they have been granted: the person's own preferences (theme, typography). It changes what the navigation
/// shows and nothing else; the permission codes of the page still exist, so what is granted or denied there is still honoured by whatever checks them.
/// </param>
public sealed record NodeSpec(
    ManifestNodeType Type,
    string Key,
    string Name,
    IReadOnlyList<NodeSpec> Children,
    IReadOnlyList<string> Actions,
    string? Icon = null,
    string? Route = null,
    bool IsPersonal = false);

/// <summary>A node with its composed code and its place in the tree, ready to be written into the catalog.</summary>
public sealed record ManifestNode(
    string Code,
    string? ParentCode,
    ManifestNodeType Type,
    string Name,
    string? Icon,
    string? Route,
    int SortOrder,
    IReadOnlyList<string> Actions,
    bool IsPersonal = false);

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
        output.Add(new ManifestNode(code, parentCode, spec.Type, spec.Name, spec.Icon, spec.Route, order, spec.Actions, spec.IsPersonal));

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

/// <summary>
/// The navigation details of a node, written after it: <c>Node.Menu("theme", "Theme", page).Icon("palette").Personal()</c>. They return a changed
/// copy, so a node can be described in one expression.
/// </summary>
public static class NodeSpecExtensions
{
    /// <summary>The icon of a module, a section or a menu, by name (an icon of the application's own set).</summary>
    public static NodeSpec Icon(this NodeSpec spec, string icon)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(icon);
        return spec with { Icon = icon };
    }

    /// <summary>Where the application takes the user for this page: an absolute path of the application, starting with a slash.</summary>
    public static NodeSpec Route(this NodeSpec spec, string route)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        if (route[0] != '/')
        {
            throw new ArgumentException($"A route is an absolute path of the application and starts with '/': '{route}'.", nameof(route));
        }

        return spec with { Route = route };
    }

    /// <summary>Open to every signed-in user: the navigation shows it without a permission. See <see cref="NodeSpec.IsPersonal"/>.</summary>
    public static NodeSpec Personal(this NodeSpec spec) => spec with { IsPersonal = true };
}
