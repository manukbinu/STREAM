using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Navigation;
using CompanyERP.Identity.Domain.Authorization;

namespace CompanyERP.Identity.Tests.Navigation;

/// <summary>
/// The rules of the menu, one by one, on small catalogs; then the real catalog (the manifests) for the three kinds of person the application
/// has: the system administrator, someone who has been given nothing, and someone who has been given one page.
/// </summary>
public sealed class NavigationBuilderTests
{
    // A small catalog. Business module "biz" (sections), a system module "sys" (menus directly), written so that ids and sort orders disagree
    // with the order they should come out in.
    //
    //   biz (module, order 0)
    //     biz.one (section 0)
    //       biz.one.alpha (menu 0)  -> biz.one.alpha.page (page)
    //       biz.one.beta  (menu 1)  -> biz.one.beta.first (page 0), biz.one.beta.second (page 1)
    //     biz.two (section 1)
    //       biz.two.gamma (menu 0)  -> biz.two.gamma.page (page)
    //   sys (module, order 1)
    //     sys.theme (menu 0)        -> sys.theme.page (page, personal)
    //     sys.admin (menu 1)        -> sys.admin.page (page)
    private static List<NavigationNodeInfo> Catalog() =>
    [
        Info(1, null, NodeType.Module, "biz", order: 0, icon: "briefcase"),
        Info(2, 1, NodeType.Section, "biz.one", order: 0),
        Info(3, 2, NodeType.Menu, "biz.one.alpha", order: 0, icon: "a"),
        Info(4, 3, NodeType.Page, "biz.one.alpha.page", order: 0, route: "/biz/alpha"),
        Info(5, 2, NodeType.Menu, "biz.one.beta", order: 1, icon: "b"),
        Info(6, 5, NodeType.Page, "biz.one.beta.first", order: 0, route: "/biz/beta/first"),
        Info(7, 5, NodeType.Page, "biz.one.beta.second", order: 1, route: "/biz/beta/second"),
        Info(8, 1, NodeType.Section, "biz.two", order: 1),
        Info(9, 8, NodeType.Menu, "biz.two.gamma", order: 0, icon: "g"),
        Info(10, 9, NodeType.Page, "biz.two.gamma.page", order: 0, route: "/biz/gamma"),
        Info(20, null, NodeType.Module, "sys", order: 1, icon: "cog"),
        Info(21, 20, NodeType.Menu, "sys.theme", order: 0, icon: "palette", personal: true),
        Info(22, 21, NodeType.Page, "sys.theme.page", order: 0, route: "/sys/theme", personal: true),
        Info(23, 20, NodeType.Menu, "sys.admin", order: 1, icon: "lock"),
        Info(24, 23, NodeType.Page, "sys.admin.page", order: 0, route: "/sys/admin"),
    ];

    private static NavigationNodeInfo Info(
        long id,
        long? parent,
        NodeType type,
        string code,
        int order,
        string? icon = null,
        string? route = null,
        bool active = true,
        bool personal = false) =>
        new(id, parent, type, code, Name: code.ToUpperInvariant(), icon, route, order, active, personal);

    private static List<NavigationNodeInfo> With(List<NavigationNodeInfo> catalog, long id, Func<NavigationNodeInfo, NavigationNodeInfo> change) =>
        [.. catalog.Select(node => node.Id == id ? change(node) : node)];

    /// <summary>One line per item, indented by depth: code, kind, icon and route. Order matters, so it is part of what is compared.</summary>
    private static List<string> Outline(IEnumerable<NavigationItem> items, int depth = 0) =>
    [
        .. items.SelectMany(item => new[] { $"{new string(' ', depth * 2)}{item.Code} [{item.Kind}] icon={item.Icon ?? "-"} route={item.Route ?? "-"}" }
            .Concat(Outline(item.Items, depth + 1))),
    ];

    private static List<string> Build(IEnumerable<NavigationNodeInfo> catalog, params string[] allowed) => Outline(NavigationBuilder.Build(catalog, allowed));

    // --- what makes a page visible -------------------------------------------------------------------------------------------------

    [Fact]
    public void A_page_the_person_may_view_is_shown_inside_its_menu_section_and_module()
    {
        Build(Catalog(), "biz.one.alpha.page.view").ShouldBe(
        [
            "biz [module] icon=briefcase route=-",
            "  biz.one [section] icon=- route=-",
            "    biz.one.alpha [menu] icon=a route=/biz/alpha",
            "sys [module] icon=cog route=-",
            "  sys.theme [menu] icon=palette route=/sys/theme",
        ]);
    }

    [Fact]
    public void Without_any_permission_and_with_nothing_personal_nothing_is_shown_not_even_an_empty_module()
    {
        var withoutPersonal = Catalog().Select(node => node with { IsPersonal = false }).ToList();

        Build(withoutPersonal).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("biz.one.alpha.page.edit")]
    [InlineData("biz.one.alpha.page.create")]
    [InlineData("biz.one.alpha.page.all")]
    public void Only_the_view_permission_shows_a_page_not_any_other_action_on_it(string permission)
    {
        Build(Catalog(), permission).Where(line => line.StartsWith("biz", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void A_permission_on_one_page_shows_that_page_and_not_its_neighbours()
    {
        var lines = Build(Catalog(), "biz.one.beta.second.view");

        lines.ShouldNotContain(line => line.Contains("alpha", StringComparison.Ordinal));
        lines.ShouldNotContain(line => line.Contains("gamma", StringComparison.Ordinal));
        lines.ShouldContain("    biz.one.beta [menu] icon=b route=/biz/beta/second");
    }

    [Fact]
    public void A_personal_page_is_shown_to_everyone_without_a_permission()
    {
        Build(Catalog()).ShouldBe(
        [
            "sys [module] icon=cog route=-",
            "  sys.theme [menu] icon=palette route=/sys/theme",
        ]);
    }

    [Fact]
    public void A_menu_marked_personal_does_not_open_pages_that_are_not_personal_themselves()
    {
        // The rule is about the page: "personal" on a menu is only a label for the menu.
        var catalog = With(Catalog(), 23, menu => menu with { IsPersonal = true });

        Build(catalog).ShouldNotContain(line => line.Contains("sys.admin", StringComparison.Ordinal));
    }

    [Fact]
    public void A_personal_page_is_shown_to_someone_who_holds_other_permissions_as_well_in_its_place_in_the_order()
    {
        Build(Catalog(), "sys.admin.page.view").ShouldBe(
        [
            "sys [module] icon=cog route=-",
            "  sys.theme [menu] icon=palette route=/sys/theme",
            "  sys.admin [menu] icon=lock route=/sys/admin",
        ]);
    }

    // --- switched-off nodes -------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_page_that_is_switched_off_is_hidden_even_if_it_is_granted_or_personal()
    {
        var granted = With(Catalog(), 4, page => page with { IsActive = false });
        Build(granted, "biz.one.alpha.page.view").Where(line => line.StartsWith("biz", StringComparison.Ordinal)).ShouldBeEmpty();

        var personal = With(Catalog(), 22, page => page with { IsActive = false });
        Build(personal).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(3L, "the menu")]
    [InlineData(2L, "the section")]
    [InlineData(1L, "the module")]
    public void Switching_off_a_node_hides_every_page_beneath_it(long id, string what)
    {
        var catalog = With(Catalog(), id, node => node with { IsActive = false });

        Build(catalog, "biz.one.alpha.page.view").Where(line => line.StartsWith("biz", StringComparison.Ordinal)).ShouldBeEmpty(what);
    }

    [Fact]
    public void Switching_off_the_module_of_a_personal_page_hides_it_too()
    {
        var catalog = With(Catalog(), 20, module => module with { IsActive = false });

        Build(catalog, "sys.admin.page.view").ShouldBeEmpty();
    }

    [Fact]
    public void A_switched_off_neighbour_does_not_hide_the_rest()
    {
        var catalog = With(Catalog(), 5, menu => menu with { IsActive = false });

        Build(catalog, "biz.one.alpha.page.view", "biz.one.beta.first.view", "biz.two.gamma.page.view").ShouldBe(
        [
            "biz [module] icon=briefcase route=-",
            "  biz.one [section] icon=- route=-",
            "    biz.one.alpha [menu] icon=a route=/biz/alpha",
            "  biz.two [section] icon=- route=-",
            "    biz.two.gamma [menu] icon=g route=/biz/gamma",
            "sys [module] icon=cog route=-",
            "  sys.theme [menu] icon=palette route=/sys/theme",
        ]);
    }

    // --- empty containers ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_section_with_nothing_to_show_is_left_out_while_its_sibling_is_shown()
    {
        var lines = Build(Catalog(), "biz.two.gamma.page.view");

        lines.ShouldContain("  biz.two [section] icon=- route=-");
        lines.ShouldNotContain(line => line.Contains("biz.one", StringComparison.Ordinal));
    }

    [Fact]
    public void A_section_or_menu_that_has_no_pages_at_all_is_never_shown()
    {
        var catalog = Catalog();
        catalog.Add(Info(30, 1, NodeType.Section, "biz.empty", order: 2));
        catalog.Add(Info(31, 30, NodeType.Menu, "biz.empty.menu", order: 0));
        catalog.Add(Info(32, 20, NodeType.Menu, "sys.nothing", order: 2, icon: "x"));

        Build(catalog, "biz.one.alpha.page.view", "sys.admin.page.view").ShouldNotContain(line => line.Contains("empty", StringComparison.Ordinal) || line.Contains("nothing", StringComparison.Ordinal));
    }

    // --- one page, or several -----------------------------------------------------------------------------------------------------

    [Fact]
    public void A_menu_with_one_visible_page_becomes_one_item_with_the_pages_route_and_no_items()
    {
        var items = NavigationBuilder.Build(Catalog(), ["biz.one.alpha.page.view"]);

        var menu = items.Single(module => module.Code == "biz").Items.Single().Items.Single();
        menu.Code.ShouldBe("biz.one.alpha", "it is the menu, not the page, that is shown");
        menu.Kind.ShouldBe("menu");
        menu.Name.ShouldBe("BIZ.ONE.ALPHA");
        menu.Icon.ShouldBe("a", "the menu's icon, not the page's");
        menu.Route.ShouldBe("/biz/alpha");
        menu.Items.ShouldBeEmpty();
    }

    [Fact]
    public void A_menu_with_several_visible_pages_has_no_route_and_the_pages_as_items()
    {
        Build(Catalog(), "biz.one.beta.first.view", "biz.one.beta.second.view").ShouldBe(
        [
            "biz [module] icon=briefcase route=-",
            "  biz.one [section] icon=- route=-",
            "    biz.one.beta [menu] icon=b route=-",
            "      biz.one.beta.first [page] icon=- route=/biz/beta/first",
            "      biz.one.beta.second [page] icon=- route=/biz/beta/second",
            "sys [module] icon=cog route=-",
            "  sys.theme [menu] icon=palette route=/sys/theme",
        ]);
    }

    [Fact]
    public void A_menu_collapses_when_only_one_of_its_pages_is_left_to_show()
    {
        var oneLeft = Build(Catalog(), "biz.one.beta.second.view");
        oneLeft.ShouldContain("    biz.one.beta [menu] icon=b route=/biz/beta/second");
        oneLeft.ShouldNotContain(line => line.Contains("[page]", StringComparison.Ordinal));

        // The same when the other page is switched off rather than not granted.
        var switchedOff = With(Catalog(), 6, page => page with { IsActive = false });
        Build(switchedOff, "biz.one.beta.first.view", "biz.one.beta.second.view").ShouldContain("    biz.one.beta [menu] icon=b route=/biz/beta/second");
    }

    [Fact]
    public void Modules_and_sections_never_carry_a_route_even_if_the_catalog_has_one()
    {
        var catalog = Catalog().Select(node => node.Type is NodeType.Module or NodeType.Section ? node with { Route = "/should-not-appear" } : node).ToList();

        var items = NavigationBuilder.Build(catalog, ["biz.one.alpha.page.view", "biz.one.beta.first.view", "biz.one.beta.second.view"]);

        Flatten(items).Where(item => item.Kind is "module" or "section").ShouldAllBe(item => item.Route == null);
    }

    [Fact]
    public void A_menu_with_several_pages_has_no_route_even_if_the_catalog_gives_the_menu_one()
    {
        var catalog = With(Catalog(), 5, menu => menu with { Route = "/menu-route" });

        var menu = Flatten(NavigationBuilder.Build(catalog, ["biz.one.beta.first.view", "biz.one.beta.second.view"])).Single(item => item.Code == "biz.one.beta");

        menu.Route.ShouldBeNull();
        menu.Items.Count.ShouldBe(2);
    }

    // --- pages without a route, and sections not defined yet -----------------------------------------------------------------------

    [Fact]
    public void A_page_without_a_route_is_never_a_menu_entry()
    {
        var catalog = With(Catalog(), 6, page => page with { Route = null });

        // The other page of the menu is the whole menu: it collapses into it.
        Build(catalog, "biz.one.beta.first.view", "biz.one.beta.second.view").ShouldContain("    biz.one.beta [menu] icon=b route=/biz/beta/second");

        // With nothing but the page that has no route, there is nothing to open, so neither the menu nor the module is shown.
        Build(catalog, "biz.one.beta.first.view").ShouldNotContain(line => line.StartsWith("biz", StringComparison.Ordinal));
    }

    [Fact]
    public void A_section_with_no_menu_in_the_catalog_is_shown_empty_when_its_module_shows_something_else()
    {
        var catalog = Catalog();
        catalog.Add(Info(60, 1, NodeType.Section, "biz.undefined", order: 5));

        Build(catalog, "biz.one.alpha.page.view").ShouldBe(
        [
            "biz [module] icon=briefcase route=-",
            "  biz.one [section] icon=- route=-",
            "    biz.one.alpha [menu] icon=a route=/biz/alpha",
            "  biz.undefined [section] icon=- route=-",
            "sys [module] icon=cog route=-",
            "  sys.theme [menu] icon=palette route=/sys/theme",
        ]);
    }

    [Fact]
    public void An_undefined_section_is_shown_where_it_stands_in_the_order_of_its_module()
    {
        var catalog = Catalog();
        catalog.Add(Info(60, 1, NodeType.Section, "biz.undefined", order: 0, active: true));
        catalog.Add(Info(61, 1, NodeType.Section, "biz.later", order: 7));

        var sections = NavigationBuilder.Build(catalog, ["biz.two.gamma.page.view"]).Single(module => module.Code == "biz").Items.Select(section => section.Code);

        // biz.one has pages the person may not view, so it is hidden (it is defined, just not for them); the two undefined ones keep their places.
        sections.ShouldBe(["biz.undefined", "biz.two", "biz.later"]);
    }

    [Fact]
    public void An_undefined_section_alone_does_not_make_its_module_appear()
    {
        var catalog = Catalog();
        catalog.Add(Info(60, 1, NodeType.Section, "biz.undefined", order: 5));

        Build(catalog).ShouldNotContain(line => line.StartsWith("biz", StringComparison.Ordinal));
    }

    [Fact]
    public void A_switched_off_section_is_not_shown_as_undefined()
    {
        var catalog = Catalog();
        catalog.Add(Info(60, 1, NodeType.Section, "biz.off", order: 5, active: false));

        Build(catalog, "biz.one.alpha.page.view").ShouldNotContain(line => line.Contains("biz.off", StringComparison.Ordinal));
    }

    [Fact]
    public void A_section_whose_menus_are_all_hidden_from_this_person_is_hidden_not_shown_as_undefined()
    {
        // biz.two has a menu, which this person may not view: the section is defined, so it is not "to be defined" for them.
        Build(Catalog(), "biz.one.alpha.page.view").ShouldNotContain(line => line.Contains("biz.two", StringComparison.Ordinal));
    }

    // --- a module the client has not defined yet -------------------------------------------------------------------------------------

    private static List<NavigationNodeInfo> CatalogWithEmptyModule(bool active = true)
    {
        var catalog = Catalog();
        catalog.Add(Info(70, null, NodeType.Module, "new", order: 2, icon: "box", active: active));
        catalog.Add(Info(71, 70, NodeType.Section, "new.one", order: 0));
        catalog.Add(Info(72, 70, NodeType.Section, "new.two", order: 1));
        return catalog;
    }

    [Fact]
    public void A_module_with_no_menu_yet_is_shown_with_its_empty_sections_to_someone_who_may_view_the_module()
    {
        Build(CatalogWithEmptyModule(), "new.view").ShouldBe(
        [
            "new [module] icon=box route=-",
            "  new.one [section] icon=- route=-",
            "  new.two [section] icon=- route=-",
            "sys [module] icon=cog route=-",
            "  sys.theme [menu] icon=palette route=/sys/theme",
        ]);
    }

    [Fact]
    public void A_module_with_no_menu_yet_is_hidden_from_someone_who_may_not_view_it_and_when_it_is_switched_off()
    {
        Build(CatalogWithEmptyModule(), "biz.one.alpha.page.view").ShouldNotContain(line => line.Contains("new", StringComparison.Ordinal));
        Build(CatalogWithEmptyModule(active: false), "new.view").ShouldNotContain(line => line.Contains("new", StringComparison.Ordinal));
    }

    [Fact]
    public void A_module_that_has_a_menu_is_not_shown_by_the_right_to_view_the_module_alone()
    {
        Build(CatalogWithEmptyModule(), "biz.view").ShouldNotContain(line => line.StartsWith("biz", StringComparison.Ordinal));
        NavigationBuilder.ModulesNotYetDefined(CatalogWithEmptyModule()).Select(module => module.Code).ShouldBe(["new"]);
    }

    [Fact]
    public void HR_and_finance_are_the_modules_not_yet_defined()
    {
        NavigationBuilder.ModulesNotYetDefined(RealCatalog()).Select(module => module.Code).ShouldBe(["hr", "finance"]);
    }

    // --- order -----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Business_modules_come_first_in_catalog_order_and_system_modules_last()
    {
        // A second business module, placed (by order) between the two modules above, and a second system module before the first.
        var catalog = Catalog();
        catalog.Add(Info(40, null, NodeType.Module, "biz2", order: 2, icon: "x"));
        catalog.Add(Info(41, 40, NodeType.Section, "biz2.sec", order: 0));
        catalog.Add(Info(42, 41, NodeType.Menu, "biz2.sec.menu", order: 0));
        catalog.Add(Info(43, 42, NodeType.Page, "biz2.sec.menu.page", order: 0, route: "/biz2"));
        catalog.Add(Info(50, null, NodeType.Module, "sys0", order: 3, icon: "y"));
        catalog.Add(Info(51, 50, NodeType.Menu, "sys0.menu", order: 0));
        catalog.Add(Info(52, 51, NodeType.Page, "sys0.menu.page", order: 0, route: "/sys0", personal: true));

        var modules = NavigationBuilder.Build(catalog, ["biz.one.alpha.page.view", "biz2.sec.menu.page.view"]).Select(module => module.Code);

        modules.ShouldBe(["biz", "biz2", "sys", "sys0"]);
    }

    [Fact]
    public void A_system_module_is_last_whatever_its_sort_order_says()
    {
        var catalog = With(With(Catalog(), 20, module => module with { SortOrder = -5 }), 1, module => module with { SortOrder = 9 });

        NavigationBuilder.Build(catalog, ["biz.one.alpha.page.view"]).Select(module => module.Code).ShouldBe(["biz", "sys"]);
    }

    [Fact]
    public void A_module_is_a_business_module_by_what_it_is_made_of_not_by_what_the_person_can_see_of_it()
    {
        // Only one menu of the system module is visible, only one page of the business module: still business first.
        NavigationBuilder.Build(Catalog(), ["biz.two.gamma.page.view", "sys.admin.page.view"]).Select(module => module.Code).ShouldBe(["biz", "sys"]);
    }

    [Fact]
    public void Siblings_follow_their_sort_order_and_equal_orders_follow_the_code()
    {
        var catalog = Catalog();
        catalog.Add(Info(60, 20, NodeType.Menu, "sys.b-tie", order: 5, icon: "t"));
        catalog.Add(Info(61, 60, NodeType.Page, "sys.b-tie.page", order: 0, route: "/b"));
        catalog.Add(Info(62, 20, NodeType.Menu, "sys.a-tie", order: 5, icon: "t"));
        catalog.Add(Info(63, 62, NodeType.Page, "sys.a-tie.page", order: 0, route: "/a"));
        catalog.Add(Info(64, 20, NodeType.Menu, "sys.first", order: -1, icon: "t"));
        catalog.Add(Info(65, 64, NodeType.Page, "sys.first.page", order: 0, route: "/first"));

        var allowed = new[] { "sys.admin.page.view", "sys.b-tie.page.view", "sys.a-tie.page.view", "sys.first.page.view" };

        NavigationBuilder.Build(catalog, allowed).Single().Items.Select(menu => menu.Code)
            .ShouldBe(["sys.first", "sys.theme", "sys.admin", "sys.a-tie", "sys.b-tie"]);
    }

    [Fact]
    public void Pages_of_a_menu_follow_their_sort_order_not_the_order_the_rows_were_read_in()
    {
        var shuffled = Enumerable.Reverse(Catalog()).ToList();

        Build(shuffled, "biz.one.beta.first.view", "biz.one.beta.second.view").ShouldBe(Build(Catalog(), "biz.one.beta.first.view", "biz.one.beta.second.view"));
        Build(shuffled, "biz.one.beta.first.view", "biz.one.beta.second.view").ShouldContain("      biz.one.beta.first [page] icon=- route=/biz/beta/first");
    }

    // --- things that are not in the menu -------------------------------------------------------------------------------------------

    [Fact]
    public void A_page_that_is_not_inside_a_menu_is_never_shown()
    {
        var catalog = Catalog();
        catalog.Add(Info(70, 2, NodeType.Page, "biz.one.stray", order: 5, route: "/stray", personal: true)); // a page straight under a section
        catalog.Add(Info(71, 1, NodeType.Page, "biz.stray", order: 5, route: "/stray2", personal: true)); // a page straight under a module

        Flatten(NavigationBuilder.Build(catalog, ["biz.one.stray.view", "biz.stray.view"])).ShouldNotContain(item => item.Code.Contains("stray", StringComparison.Ordinal));
    }

    [Fact]
    public void A_node_whose_parent_is_missing_is_never_shown()
    {
        var catalog = Catalog();
        catalog.Add(Info(80, 999, NodeType.Menu, "orphan", order: 0));
        catalog.Add(Info(81, 80, NodeType.Page, "orphan.page", order: 0, route: "/orphan", personal: true));
        catalog.Add(Info(82, null, NodeType.Menu, "rootless", order: 0));

        Flatten(NavigationBuilder.Build(catalog, ["orphan.page.view"])).ShouldNotContain(item => item.Code.Contains("orphan", StringComparison.Ordinal) || item.Code == "rootless");
    }

    [Fact]
    public void Only_the_four_kinds_appear_and_nothing_to_sign_out()
    {
        var items = Flatten(NavigationBuilder.Build(Catalog(), ["biz.one.beta.first.view", "biz.one.beta.second.view"])).ToList();

        items.Select(item => item.Kind).Distinct().Order().ShouldBe(["menu", "module", "page", "section"]);
        items.ShouldNotContain(item => item.Code.Contains("logout", StringComparison.OrdinalIgnoreCase) || item.Name.Contains("sign out", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_permissions_may_arrive_in_any_form_a_list_a_set_or_an_array()
    {
        var expected = Build(Catalog(), "biz.one.alpha.page.view");

        Outline(NavigationBuilder.Build(Catalog(), new List<string> { "biz.one.alpha.page.view" })).ShouldBe(expected);
        Outline(NavigationBuilder.Build(Catalog(), new HashSet<string> { "biz.one.alpha.page.view" })).ShouldBe(expected);
        Outline(NavigationBuilder.Build(Catalog(), new[] { "biz.one.alpha.page.view" }.Select(code => code))).ShouldBe(expected);
    }

    [Fact]
    public void Permission_codes_are_compared_exactly_not_ignoring_case()
    {
        Build(Catalog(), "BIZ.ONE.ALPHA.PAGE.VIEW").Where(line => line.StartsWith("biz", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    private static IEnumerable<NavigationItem> Flatten(IEnumerable<NavigationItem> items) =>
        items.SelectMany(item => new[] { item }.Concat(Flatten(item.Items)));

    // --- the real catalog --------------------------------------------------------------------------------------------------------------

    /// <summary>The manifests as the migrator writes them into the catalog: ids in order, a module's sort order its position in the list.</summary>
    private static List<NavigationNodeInfo> RealCatalog()
    {
        var nodes = new List<NavigationNodeInfo>();
        var ids = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var (manifest, position) in PermissionManifests.All.Select((manifest, position) => (manifest, position)))
        {
            foreach (var node in manifest.Nodes())
            {
                var id = ids.Count + 1;
                ids[node.Code] = id;
                nodes.Add(new NavigationNodeInfo(
                    id,
                    node.ParentCode is null ? null : ids[node.ParentCode],
                    (NodeType)(int)node.Type,
                    node.Code,
                    node.Name,
                    node.Icon,
                    node.Route,
                    node.ParentCode is null ? position : node.SortOrder,
                    IsActive: true,
                    node.IsPersonal));
            }
        }

        return nodes;
    }

    private static readonly string[] PersonalMenus =
    [
        "  settings.typography [menu] icon=type route=/settings/typography",
        "  settings.theme [menu] icon=palette route=/settings/theme",
        "  settings.navbar [menu] icon=panel-top route=/settings/navbar",
        "  settings.sidebar [menu] icon=panel-left route=/settings/sidebar",
        "  settings.layout [menu] icon=layout-dashboard route=/settings/layout",
        "  settings.mail [menu] icon=mail route=/settings/mail",
    ];

    [Fact]
    public void Someone_who_holds_every_permission_sees_every_page_of_the_catalog()
    {
        var everything = PermissionManifests.All.SelectMany(manifest => manifest.PermissionCodes());

        Build(RealCatalog(), [.. everything]).ShouldBe(
        [
            "administration [module] icon=building-2 route=-",
            "  administration.basic [section] icon=layers route=-",
            "    administration.basic.companies [menu] icon=building route=/administration/companies",
            "    administration.basic.branches [menu] icon=map-pin route=/administration/branches",
            "    administration.basic.users [menu] icon=users route=/administration/users",
            "    administration.basic.roles [menu] icon=shield-check route=/administration/roles",
            "    administration.basic.countries [menu] icon=globe route=/administration/countries",
            "    administration.basic.financial-management [menu] icon=calendar-days route=-",
            "      administration.basic.financial-management.financial-year [page] icon=- route=/administration/financial-years",
            "      administration.basic.financial-management.financial-period [page] icon=- route=/administration/financial-periods",
            "  administration.activity [section] icon=clock route=-",
            "    administration.activity.activity-logs [menu] icon=history route=/administration/activity-log",
            "    administration.activity.deleted-records [menu] icon=trash-2 route=/administration/deleted-records",
            "  administration.report [section] icon=table route=-",
            "  administration.settings [section] icon=wrench route=-",
            "    administration.settings.mail-configuration [menu] icon=mail route=/administration/mail-configuration",
            "operations [module] icon=briefcase route=-",
            "  operations.basic [section] icon=layers route=-",
            "    operations.basic.customers [menu] icon=handshake route=/operations/customers",
            "    operations.basic.supplier-categories [menu] icon=tags route=/operations/supplier-categories",
            "    operations.basic.suppliers [menu] icon=truck route=/operations/suppliers",
            "    operations.basic.payment-schedules [menu] icon=calendar-clock route=/operations/payment-schedules",
            "    operations.basic.terms-and-conditions [menu] icon=scroll-text route=/operations/terms-and-conditions",
            "    operations.basic.document-types [menu] icon=file-text route=/operations/document-types",
            "    operations.basic.rfq-types [menu] icon=tags route=/operations/rfq-types",
            "    operations.basic.charge-types [menu] icon=tags route=/operations/charge-types",
            "  operations.activity [section] icon=clock route=-",
            "    operations.activity.rfqs [menu] icon=file-question route=/operations/rfqs",
            "    operations.activity.supplier-quotations [menu] icon=inbox route=/operations/supplier-quotations",
            "    operations.activity.price-comparisons [menu] icon=scale route=/operations/price-comparisons",
            "    operations.activity.cost-sheets [menu] icon=wallet route=/operations/cost-sheets",
            "    operations.activity.proposals [menu] icon=file-text route=/operations/proposals",
            "  operations.report [section] icon=table route=-",
            "  operations.settings [section] icon=wrench route=-",
            "    operations.settings.branch-settings [menu] icon=sliders-horizontal route=/operations/branch-settings",
            "    operations.settings.rfq-settings [menu] icon=sliders-horizontal route=/operations/rfq-settings",
            "    operations.settings.mail-configuration [menu] icon=mail route=/operations/mail-configuration",
            "procurement [module] icon=shopping-cart route=-",
            "  procurement.basic [section] icon=layers route=-",
            "    procurement.basic.items [menu] icon=package route=/procurement/items",
            "    procurement.basic.product-groups [menu] icon=folder-tree route=/procurement/product-groups",
            "    procurement.basic.units-of-measure [menu] icon=ruler route=/procurement/units-of-measure",
            "    procurement.basic.product-certificates [menu] icon=shield-check route=/procurement/product-certificates",
            "  procurement.activity [section] icon=clock route=-",
            "  procurement.report [section] icon=table route=-",
            "  procurement.settings [section] icon=wrench route=-",
            "settings [module] icon=settings route=-",
            .. PersonalMenus,
            "  settings.login-page [menu] icon=log-in route=/settings/login-page",
            "  settings.organization-defaults [menu] icon=sliders-horizontal route=/settings/organization-defaults",
        ]);
    }

    [Fact]
    public void Every_page_of_every_module_is_somewhere_in_the_menu_of_someone_who_may_view_everything()
    {
        var views = PermissionManifests.All.SelectMany(manifest => manifest.PermissionCodes()).Where(code => code.EndsWith(".view", StringComparison.Ordinal)).ToList();

        var shown = Flatten(NavigationBuilder.Build(RealCatalog(), views)).Where(item => item.Route is not null).Select(item => item.Route!).Order().ToList();
        var routes = PermissionManifests.All.SelectMany(manifest => manifest.Nodes()).Where(node => node.Type == ManifestNodeType.Page && node.Route is not null).Select(node => node.Route!).Order().ToList();

        shown.ShouldBe(routes);
    }

    [Fact]
    public void Someone_who_has_been_given_nothing_sees_only_the_personal_settings()
    {
        Build(RealCatalog()).ShouldBe(["settings [module] icon=settings route=-", .. PersonalMenus]);
    }

    [Fact]
    public void Someone_who_may_view_companies_sees_that_one_page_and_the_personal_settings()
    {
        Build(RealCatalog(), PermissionCodes.Administration.Basic.Companies.Company.View).ShouldBe(
        [
            "administration [module] icon=building-2 route=-",
            "  administration.basic [section] icon=layers route=-",
            "    administration.basic.companies [menu] icon=building route=/administration/companies",
            "  administration.report [section] icon=table route=-",
            "settings [module] icon=settings route=-",
            .. PersonalMenus,
        ]);
    }

    [Fact]
    public void Financial_management_shows_as_a_menu_with_two_entries_for_someone_who_may_view_both_pages_and_collapses_to_the_one_they_may_view()
    {
        var year = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.View;
        var period = PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.View;

        Build(RealCatalog(), year, period).Skip(2).Take(3).ShouldBe(
        [
            "    administration.basic.financial-management [menu] icon=calendar-days route=-",
            "      administration.basic.financial-management.financial-year [page] icon=- route=/administration/financial-years",
            "      administration.basic.financial-management.financial-period [page] icon=- route=/administration/financial-periods",
        ]);

        // With one page to open, the menu is that page: it has its route and no entries of its own.
        Build(RealCatalog(), period).Skip(2).Take(1).ShouldBe(["    administration.basic.financial-management [menu] icon=calendar-days route=/administration/financial-periods"]);
        Build(RealCatalog(), year).Skip(2).Take(1).ShouldBe(["    administration.basic.financial-management [menu] icon=calendar-days route=/administration/financial-years"]);
    }

    [Fact]
    public void The_actions_of_the_life_cycle_do_not_show_a_page_only_the_right_to_view_it_does()
    {
        var opening = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Open;

        Build(RealCatalog(), opening, PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Reopen).ShouldBe(["settings [module] icon=settings route=-", .. PersonalMenus]);
    }

    [Fact]
    public void The_users_access_page_is_a_tab_of_the_record_and_never_a_menu_entry()
    {
        // Someone who may view the user page and its access tab has one entry, Users, which is the user page; the access tab adds nothing to the menu.
        Build(RealCatalog(), PermissionCodes.Administration.Basic.Users.User.View, PermissionCodes.Administration.Basic.Users.Access.View)
            .Skip(2).Take(1).ShouldBe(["    administration.basic.users [menu] icon=users route=/administration/users"]);

        // Someone who may only view the access tab has nothing to open, so the module is not shown at all.
        Build(RealCatalog(), PermissionCodes.Administration.Basic.Users.Access.View).ShouldBe(["settings [module] icon=settings route=-", .. PersonalMenus]);
    }

    [Fact]
    public void Login_page_and_organization_defaults_are_not_personal_so_they_need_their_permission()
    {
        var withoutThem = Build(RealCatalog());
        withoutThem.ShouldNotContain(line => line.Contains("login-page", StringComparison.Ordinal) || line.Contains("organization-defaults", StringComparison.Ordinal));

        Build(RealCatalog(), PermissionCodes.Settings.LoginPage.View).ShouldContain("  settings.login-page [menu] icon=log-in route=/settings/login-page");
    }
}
