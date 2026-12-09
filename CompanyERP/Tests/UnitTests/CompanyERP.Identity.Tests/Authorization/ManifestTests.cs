using System.Reflection;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Domain.Authorization;

namespace CompanyERP.Identity.Tests.Authorization;

/// <summary>The manifests describe each module's permissions once; these tests keep them well-formed and keep the code constants honest.</summary>
public sealed class ManifestTests
{
    private static readonly string[] BusinessSections = ["basic", "activity", "report", "settings"];

    public static TheoryData<string> Modules => [.. PermissionManifests.All.Select(manifest => manifest.ModuleCode)];

    private static PermissionManifest Manifest(string module) => PermissionManifests.All.Single(manifest => manifest.ModuleCode == module);

    [Fact]
    public void Codes_are_unique_across_every_module()
    {
        var codes = PermissionManifests.All.SelectMany(manifest => manifest.Nodes()).Select(node => node.Code).ToList();

        codes.Distinct().Count().ShouldBe(codes.Count);
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Every_code_is_its_parents_code_and_its_key(string module)
    {
        var nodes = Manifest(module).Nodes();

        foreach (var node in nodes.Where(node => node.ParentCode is not null))
        {
            node.Code.ShouldStartWith(node.ParentCode + ".");
            nodes.ShouldContain(candidate => candidate.Code == node.ParentCode, $"{node.Code} has a parent in the manifest");
        }
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Levels_nest_in_the_only_legal_ways(string module)
    {
        var nodes = Manifest(module).Nodes();
        var byCode = nodes.ToDictionary(node => node.Code);

        foreach (var node in nodes.Where(node => node.ParentCode is not null))
        {
            var parent = byCode[node.ParentCode!].Type;
            var legal = node.Type switch
            {
                ManifestNodeType.Section => parent == ManifestNodeType.Module,
                ManifestNodeType.Menu => parent is ManifestNodeType.Module or ManifestNodeType.Section,
                ManifestNodeType.Page => parent == ManifestNodeType.Menu,
                _ => false,
            };
            legal.ShouldBeTrue($"{node.Code} ({node.Type}) sits under a {parent}");
        }
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Only_pages_have_actions_and_every_page_has_known_ones(string module)
    {
        var known = PermissionActions.Definitions.Select(definition => definition.Code).ToHashSet();

        foreach (var node in Manifest(module).Nodes())
        {
            if (node.Type == ManifestNodeType.Page)
            {
                node.Actions.ShouldNotBeEmpty(node.Code);
                node.Actions.ShouldAllBe(action => known.Contains(action) && action != PermissionActions.All, node.Code);
                node.Actions.Distinct().Count().ShouldBe(node.Actions.Count, node.Code);
            }
            else
            {
                node.Actions.ShouldBeEmpty(node.Code);
            }
        }
    }

    [Fact]
    public void Administration_is_a_business_module_with_the_four_standard_sections()
    {
        var sections = Manifest("administration").Nodes().Where(node => node.Type == ManifestNodeType.Section).Select(node => node.Name.ToLowerInvariant());

        sections.ShouldBe(BusinessSections.Select(section => section));
    }

    [Fact]
    public void Settings_is_a_system_module_whose_menus_hang_directly_from_the_module()
    {
        var nodes = Manifest("settings").Nodes();

        nodes.ShouldNotContain(node => node.Type == ManifestNodeType.Section);
        nodes.Where(node => node.Type == ManifestNodeType.Menu).Select(node => node.Name).ShouldBe(
            ["Typography", "Theme", "Navbar", "Sidebar", "Layout", "Login Page", "Organization Defaults"]);
        nodes.Where(node => node.Type == ManifestNodeType.Menu).ShouldAllBe(menu => menu.ParentCode == "settings");
    }

    [Fact]
    public void The_administration_menus_are_the_ones_the_specification_names()
    {
        var menus = Manifest("administration").Nodes().Where(node => node.Type == ManifestNodeType.Menu).Select(node => node.Name);

        menus.ShouldBe(["Company", "Branch", "User", "Role", "Activity Log"]);
    }

    [Fact]
    public void Managing_a_users_access_and_a_roles_permissions_are_pages_of_their_own()
    {
        var pages = Manifest("administration").Nodes().Where(node => node.Type == ManifestNodeType.Page).Select(node => node.Code).ToList();

        pages.ShouldContain(PermissionCodes.Administration.Basic.Users.User.Page);
        pages.ShouldContain(PermissionCodes.Administration.Basic.Users.Access.Page);
        pages.ShouldContain(PermissionCodes.Administration.Basic.Roles.Role.Page);
        pages.ShouldContain(PermissionCodes.Administration.Basic.Roles.Permissions.Page);
    }

    [Fact]
    public void Permission_codes_are_the_page_code_a_dot_and_the_action()
    {
        var company = Manifest("administration").PermissionCodes().Where(code => code.StartsWith("administration.basic.companies.company.", StringComparison.Ordinal));

        company.ShouldBe(PermissionActions.Records.Select(action => $"administration.basic.companies.company.{action}"));
    }

    // --- what the navigation shows ---------------------------------------------------------------------------------------------

    /// <summary>The icons the application's own set offers for these menus: the names the specification gives, which the screens look up by name.</summary>
    private static readonly Dictionary<string, string> Icons = new()
    {
        ["administration"] = "building-2",
        ["settings"] = "settings",
        ["administration.basic.companies"] = "building",
        ["administration.basic.branches"] = "map-pin",
        ["administration.basic.users"] = "users",
        ["administration.basic.roles"] = "shield-check",
        ["administration.activity.activity-logs"] = "history",
        ["settings.typography"] = "type",
        ["settings.theme"] = "palette",
        ["settings.navbar"] = "panel-top",
        ["settings.sidebar"] = "panel-left",
        ["settings.layout"] = "layout-dashboard",
        ["settings.login-page"] = "log-in",
        ["settings.organization-defaults"] = "sliders-horizontal",
    };

    private static readonly Dictionary<string, string> Routes = new()
    {
        ["administration.basic.companies.company"] = "/administration/companies",
        ["administration.basic.branches.branch"] = "/administration/branches",
        ["administration.basic.users.user"] = "/administration/users",
        ["administration.basic.roles.role"] = "/administration/roles",
        ["administration.activity.activity-logs.activity-log"] = "/administration/activity-log",
        ["settings.typography.typography"] = "/settings/typography",
        ["settings.theme.theme"] = "/settings/theme",
        ["settings.navbar.navbar"] = "/settings/navbar",
        ["settings.sidebar.sidebar"] = "/settings/sidebar",
        ["settings.layout.layout"] = "/settings/layout",
        ["settings.login-page.login-page"] = "/settings/login-page",
        ["settings.organization-defaults.organization-defaults"] = "/settings/organization-defaults",
    };

    private static List<ManifestNode> AllNodes() => [.. PermissionManifests.All.SelectMany(manifest => manifest.Nodes())];

    [Fact]
    public void Every_module_and_every_menu_has_the_icon_the_specification_names_and_nothing_else_has_one()
    {
        var withIcon = AllNodes().Where(node => node.Icon is not null).ToDictionary(node => node.Code, node => node.Icon!);

        withIcon.ShouldBe(Icons, ignoreOrder: true);
        AllNodes().Where(node => node.Type is ManifestNodeType.Module or ManifestNodeType.Menu).ShouldAllBe(node => node.Icon != null);
    }

    [Fact]
    public void Every_page_has_the_route_the_specification_names_and_nothing_else_has_one()
    {
        var withRoute = AllNodes().Where(node => node.Route is not null).ToDictionary(node => node.Code, node => node.Route!);

        withRoute.ShouldBe(Routes, ignoreOrder: true);
    }

    [Fact]
    public void The_pages_without_a_route_are_the_tabs_of_a_record_and_nothing_else()
    {
        // A user's access and a role's permissions open inside the user's and the role's record (docs/adr/0015): permissions to give apart, not places to go.
        AllNodes().Where(node => node.Type == ManifestNodeType.Page && node.Route is null).Select(node => node.Code).Order().ToList().ShouldBe(
            [PermissionCodes.Administration.Basic.Roles.Permissions.Page, PermissionCodes.Administration.Basic.Users.Access.Page]);
    }

    [Fact]
    public void Routes_are_absolute_paths_of_the_application_and_no_two_pages_share_one()
    {
        var routes = AllNodes().Where(node => node.Route is not null).Select(node => node.Route!).ToList();

        routes.ShouldAllBe(route => route.StartsWith('/') && !route.EndsWith('/') && !route.Contains(' ', StringComparison.Ordinal) && !route.Contains("//", StringComparison.Ordinal));
        routes.Distinct(StringComparer.Ordinal).Count().ShouldBe(routes.Count);
    }

    [Fact]
    public void Only_the_personal_settings_pages_and_their_menus_are_personal()
    {
        string[] personal = ["typography", "theme", "navbar", "sidebar", "layout"];
        var expected = personal.SelectMany(name => new[] { $"settings.{name}", $"settings.{name}.{name}" }).Order().ToList();

        AllNodes().Where(node => node.IsPersonal).Select(node => node.Code).Order().ToList().ShouldBe(expected);
    }

    [Fact]
    public void Login_page_and_organization_defaults_stay_under_permission_control()
    {
        var nodes = AllNodes();

        nodes.Single(node => node.Code == "settings.login-page.login-page").IsPersonal.ShouldBeFalse();
        nodes.Single(node => node.Code == "settings.organization-defaults.organization-defaults").IsPersonal.ShouldBeFalse();
    }

    [Fact]
    public void A_personal_page_still_has_its_permission_codes_so_it_can_be_granted_and_denied_like_any_other()
    {
        PermissionManifests.Settings.PermissionCodes().ShouldContain("settings.theme.theme.view");
        PermissionManifests.Settings.PermissionCodes().ShouldContain("settings.theme.theme.edit");
    }

    [Fact]
    public void The_modules_are_listed_business_first_and_that_list_is_the_order_they_are_given()
    {
        PermissionManifests.All.Select(manifest => manifest.ModuleCode).ShouldBe(["administration", "settings"]);
    }

    [Fact]
    public void The_fluent_builders_describe_a_node_without_changing_what_it_was()
    {
        var page = Node.Page("p", "P", PermissionActions.Settings);
        var menu = Node.Menu("m", "M", page.Route("/m/p").Personal()).Icon("star").Personal();

        menu.Icon.ShouldBe("star");
        menu.IsPersonal.ShouldBeTrue();
        menu.Children.Single().Route.ShouldBe("/m/p");
        menu.Children.Single().IsPersonal.ShouldBeTrue();
        menu.Children.Single().Actions.ShouldBe(PermissionActions.Settings);

        page.Route.ShouldBeNull("the original is not touched: a node is a value");
        page.IsPersonal.ShouldBeFalse();
    }

    [Fact]
    public void The_navigation_details_reach_the_nodes_the_catalog_is_written_from()
    {
        var manifest = new PermissionManifest(Node.Module("mod", "Mod", Node.Menu("menu", "Menu", Node.Page("page", "Page", PermissionActions.Settings).Route("/mod/page").Personal()).Icon("star")).Icon("box"));

        var nodes = manifest.Nodes().ToDictionary(node => node.Code);

        nodes["mod"].Icon.ShouldBe("box");
        nodes["mod.menu"].Icon.ShouldBe("star");
        nodes["mod.menu"].IsPersonal.ShouldBeFalse();
        nodes["mod.menu.page"].Route.ShouldBe("/mod/page");
        nodes["mod.menu.page"].IsPersonal.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("relative/path")]
    [InlineData("settings")]
    public void A_route_that_is_not_an_absolute_path_is_refused_when_the_manifest_is_written(string route)
    {
        Should.Throw<ArgumentException>(() => Node.Page("p", "P", PermissionActions.Settings).Route(route));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_blank_icon_is_refused_when_the_manifest_is_written(string icon)
    {
        Should.Throw<ArgumentException>(() => Node.Menu("m", "M").Icon(icon));
    }

    // --- the constants ---------------------------------------------------------------------------------------------------------

    private static IEnumerable<string> ConstantsIn(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(field => field is { IsLiteral: true, IsInitOnly: false } && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Concat(type.GetNestedTypes().SelectMany(ConstantsIn));

    [Fact]
    public void Every_code_constant_names_something_in_a_manifest()
    {
        var known = PermissionManifests.All
            .SelectMany(manifest => manifest.Nodes().Select(node => node.Code).Concat(manifest.PermissionCodes()))
            .ToHashSet();

        ConstantsIn(typeof(PermissionCodes)).Where(code => !known.Contains(code)).ShouldBeEmpty();
    }

    [Fact]
    public void Every_permission_of_the_administration_module_has_a_constant()
    {
        var constants = ConstantsIn(typeof(PermissionCodes)).ToHashSet();

        Manifest("administration").PermissionCodes().Where(code => !constants.Contains(code)).ShouldBeEmpty();
    }

    [Fact]
    public void The_engines_all_actions_code_is_the_contracts_one()
    {
        ActionCodes.All.ShouldBe(PermissionActions.All);
    }
}
