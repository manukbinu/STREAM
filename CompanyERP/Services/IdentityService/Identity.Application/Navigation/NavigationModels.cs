using CompanyERP.Identity.Domain.Authorization;

namespace CompanyERP.Identity.Application.Navigation;

/// <summary>What an item of the menu is. The words travel to the application as they are written here.</summary>
public static class NavigationKinds
{
    public const string Module = "module";

    public const string Section = "section";

    public const string Menu = "menu";

    public const string Page = "page";
}

/// <summary>One node of the permission catalog as the menu sees it: where it stands, what it is called and shows, and whether it is switched on.</summary>
/// <param name="Icon">The icon of a module or a menu. Null for none.</param>
/// <param name="Route">The path of a page. Null for a node that only holds others.</param>
/// <param name="SortOrder">The place among its siblings; for a module, among the modules.</param>
/// <param name="IsPersonal">Open to every signed-in user, so the page is shown without a permission to view it.</param>
public sealed record NavigationNodeInfo(
    long Id,
    long? ParentId,
    NodeType Type,
    string Code,
    string Name,
    string? Icon,
    string? Route,
    int SortOrder,
    bool IsActive,
    bool IsPersonal);

/// <summary>
/// One entry of the menu: a module, a section, a menu or a page. A menu with a single page to show carries that page's route and has no items
/// (it is the link); a menu with several has no route and the pages as its items. Modules and sections never have a route. A section with no items at
/// all is one the client has not defined yet: the application shows it as "to be defined".
/// </summary>
public sealed record NavigationItem(
    string Code,
    string Name,
    string Kind,
    string? Icon,
    string? Route,
    IReadOnlyList<NavigationItem> Items);

/// <summary>The menu of the signed-in user, and the version of their permissions it was made from (the one the application also reads from <c>X-Authz-Version</c>).</summary>
public sealed record MyNavigation(long Version, IReadOnlyList<NavigationItem> Modules);
