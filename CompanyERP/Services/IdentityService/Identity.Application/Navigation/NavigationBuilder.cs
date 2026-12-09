using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Domain.Authorization;

namespace CompanyERP.Identity.Application.Navigation;

/// <summary>
/// Builds a person's menu from the permission catalog and the permissions they hold. A pure function of both, so the rules are tested without
/// a database and the screen can only show what the endpoints would let the person open.
///
/// <list type="number">
/// <item>A page is shown when it and every node above it is switched on, and either the page is personal (open to every signed-in user) or the
/// person may view it (their permissions include <c>&lt;page code&gt;.view</c>). Nothing else is ever shown.</item>
/// <item>A menu, a section and a module are shown only if they hold at least one page that is shown.</item>
/// <item>A menu with exactly one page to show collapses into that page: a <c>menu</c> item carrying the page's route and no items. With several, the
/// menu has no route and the pages are its items.</item>
/// <item>Business modules (the ones whose children are sections) come first, in the order of the catalog; system modules (whose children are menus,
/// Settings) come last. Everything else follows its sort order, and equal orders its code, so the result never depends on the order rows were read in.</item>
/// </list>
/// Signing out is not in the menu: the application adds it.
/// </summary>
public static class NavigationBuilder
{
    public static IReadOnlyList<NavigationItem> Build(IEnumerable<NavigationNodeInfo> nodes, IEnumerable<string> allowedCodes)
    {
        var walk = new Walk([.. nodes], new HashSet<string>(allowedCodes, StringComparer.Ordinal));
        return [.. walk.Modules().Select(walk.Module).OfType<NavigationItem>()];
    }

    private sealed class Walk
    {
        private readonly List<NavigationNodeInfo> _nodes;
        private readonly ILookup<long, NavigationNodeInfo> _children;
        private readonly HashSet<string> _allowed;

        public Walk(List<NavigationNodeInfo> nodes, HashSet<string> allowed)
        {
            _nodes = nodes;
            _allowed = allowed;
            _children = nodes.Where(node => node.ParentId is not null).ToLookup(node => node.ParentId!.Value);
        }

        /// <summary>The modules in the order they are shown: business modules, then system modules.</summary>
        public IEnumerable<NavigationNodeInfo> Modules() => _nodes
            .Where(node => node.ParentId is null && node.Type == NodeType.Module)
            .OrderBy(module => IsBusiness(module) ? 0 : 1)
            .ThenBy(module => module.SortOrder)
            .ThenBy(module => module.Code, StringComparer.Ordinal);

        public NavigationItem? Module(NavigationNodeInfo module) => Container(module, NavigationKinds.Module);

        /// <summary>A module or a section: shown if anything inside it is. A node that is switched off is not entered, so what is beneath it is never shown.</summary>
        private NavigationItem? Container(NavigationNodeInfo node, string kind)
        {
            if (!node.IsActive)
            {
                return null;
            }

            var items = Children(node)
                .Select(child => child.Type switch
                {
                    NodeType.Section when node.Type == NodeType.Module => Container(child, NavigationKinds.Section),
                    NodeType.Menu => Menu(child),
                    _ => null, // a page is only ever shown inside its menu
                })
                .OfType<NavigationItem>()
                .ToList();

            return items.Count == 0 ? null : new NavigationItem(node.Code, node.Name, kind, node.Icon, Route: null, items);
        }

        private NavigationItem? Menu(NavigationNodeInfo menu)
        {
            if (!menu.IsActive)
            {
                return null;
            }

            var pages = Children(menu).Where(child => child.Type == NodeType.Page && IsShown(child)).ToList();

            return pages.Count switch
            {
                0 => null,
                1 => new NavigationItem(menu.Code, menu.Name, NavigationKinds.Menu, menu.Icon, pages[0].Route, []),
                _ => new NavigationItem(
                    menu.Code,
                    menu.Name,
                    NavigationKinds.Menu,
                    menu.Icon,
                    Route: null,
                    [.. pages.Select(page => new NavigationItem(page.Code, page.Name, NavigationKinds.Page, page.Icon, page.Route, []))]),
            };
        }

        private bool IsShown(NavigationNodeInfo page) =>
            page.IsActive && (page.IsPersonal || _allowed.Contains($"{page.Code}.{PermissionActions.View}"));

        // A module is a business module when it is made of sections, however many of them this person can see into.
        private bool IsBusiness(NavigationNodeInfo module) => Children(module).Any(child => child.Type == NodeType.Section);

        private IEnumerable<NavigationNodeInfo> Children(NavigationNodeInfo node) => _children[node.Id]
            .OrderBy(child => child.SortOrder)
            .ThenBy(child => child.Code, StringComparer.Ordinal);
    }
}
