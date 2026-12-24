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

    [Theory]
    [InlineData("hr", "HR")]
    [InlineData("finance", "Finance")]
    public void A_module_that_is_not_defined_yet_is_the_four_standard_sections_and_nothing_else(string module, string name)
    {
        var nodes = Manifest(module).Nodes();

        nodes[0].Name.ShouldBe(name);
        nodes.Skip(1).Select(node => (node.Code, node.Type)).ShouldBe(BusinessSections.Select(section => ($"{module}.{section}", ManifestNodeType.Section)));
        Manifest(module).PermissionCodes().ShouldBeEmpty();
    }

    [Fact]
    public void Operations_has_the_menus_the_client_asked_for_in_its_basic_activity_and_settings_sections()
    {
        var nodes = Manifest("operations").Nodes();

        nodes.Where(node => node.Type == ManifestNodeType.Section).Select(node => node.Name.ToLowerInvariant()).ShouldBe(BusinessSections);
        nodes.Where(node => node.ParentCode == "operations.basic").Select(node => node.Name).ShouldBe(["Customer", "Supplier Category", "Supplier", "Payment Schedule", "Terms and Conditions", "Document Type", "RFQ Type", "Charge Type"]);
        nodes.Where(node => node.ParentCode == "operations.activity").Select(node => node.Name).ShouldBe(["RFQ", "Supplier Quotation", "Price Comparison", "Cost Sheet", "Proposal"]);
        nodes.Where(node => node.ParentCode == "operations.settings").Select(node => node.Name).ShouldBe(["Branch-wise Settings", "RFQ Settings", "Mail Configuration"]);
        nodes.ShouldNotContain(node => node.ParentCode == "operations.report");

        // Each person's own mail (docs/adr/0054): a page to find it from, with nothing to grant but to see it, because what it saves is the person's own.
        nodes.Single(node => node.Code == "operations.settings.mail-configuration.mail-configuration").Actions.ShouldBe(["view"]);

        // The RFQ is the one page that can also be sent: it has the usual actions of a page of records and the one to send it on (docs/adr/0044).
        Manifest("operations").Nodes().Single(node => node.Code == "operations.activity.rfqs.rfq").Actions
            .ShouldBe(["view", "create", "edit", "delete", "restore", "send", "export", "print"]);

        // The principal documents of an RFQ's bid are a tab of its window with a right of its own, to see and to change (docs/adr/0059): under the RFQ menu, and no menu of their own.
        var principal = Manifest("operations").Nodes().Single(node => node.Code == PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.Page);
        principal.Actions.ShouldBe(["view", "edit"]);
        principal.ParentCode.ShouldBe(PermissionCodes.Operations.Activity.Rfqs.Menu);
        principal.Route.ShouldBeNull();
        nodes.Where(node => node.ParentCode == PermissionCodes.Operations.Activity.Rfqs.Menu).Select(node => node.Name).ShouldBe(["RFQ", "Principal documents"]);

        // What suppliers quote is a page of records like any other (docs/adr/0067). Sending a revision takes the RFQ's Send, so there is no second right to write to suppliers.
        nodes.Single(node => node.Code == PermissionCodes.Operations.Activity.SupplierQuotations.SupplierQuotation.Page).Actions.ShouldBe(PermissionActions.Records);

        // So is the comparison of their prices (docs/adr/0069): completing one, and taking it back, is a change of it like any other.
        nodes.Single(node => node.Code == PermissionCodes.Operations.Activity.PriceComparisons.PriceComparison.Page).Actions.ShouldBe(PermissionActions.Records);

        // A cost sheet too (docs/adr/0070). There is no right to approve one: that is for the members of the role the company chooses, as with an RFQ.
        nodes.Single(node => node.Code == PermissionCodes.Operations.Activity.CostSheets.CostSheet.Page).Actions.ShouldBe(PermissionActions.Records);

        // A proposal goes to the customer and ends the work (docs/adr/0071): sending it, deciding how it ended and opening it again are rights of their own.
        nodes.Single(node => node.Code == PermissionCodes.Operations.Activity.Proposals.Proposal.Page).Actions
            .ShouldBe(["view", "create", "edit", "delete", "restore", "send", "finalise", "reopen", "export", "print"], ignoreOrder: true);
        nodes.Single(node => node.Code == PermissionCodes.Operations.Basic.ChargeTypes.ChargeType.Page).Actions.ShouldBe(PermissionActions.Records);
    }

    [Fact]
    public void Procurement_has_the_item_and_the_lists_it_picks_from_in_its_basic_section_and_nothing_else_yet()
    {
        var nodes = Manifest("procurement").Nodes();

        nodes[0].Name.ShouldBe("Procurement");
        nodes.Where(node => node.Type == ManifestNodeType.Section).Select(node => node.Name.ToLowerInvariant()).ShouldBe(BusinessSections);
        nodes.Where(node => node.ParentCode == "procurement.basic").Select(node => node.Name).ShouldBe(["Item", "Item Group", "Unit of Measure", "Product Certificate"]);
        nodes.ShouldNotContain(node => node.ParentCode == "procurement.activity" || node.ParentCode == "procurement.report" || node.ParentCode == "procurement.settings");

        // Four pages, each with the usual actions of a page of records. A manufacturer is a supplier of the Manufacturer category (docs/adr/0063): it has no page of its own.
        Manifest("procurement").PermissionCodes().Count.ShouldBe(4 * PermissionActions.Records.Count);
        nodes.ShouldNotContain(node => node.Code.Contains("manufacturers", StringComparison.Ordinal));
    }

    [Fact]
    public void Settings_is_a_system_module_whose_menus_hang_directly_from_the_module()
    {
        var nodes = Manifest("settings").Nodes();

        nodes.ShouldNotContain(node => node.Type == ManifestNodeType.Section);
        nodes.Where(node => node.Type == ManifestNodeType.Menu).Select(node => node.Name).ShouldBe(
            ["Typography", "Theme", "Navbar", "Sidebar", "Layout", "Mail", "Login Page", "Organization Defaults"]);
        nodes.Where(node => node.Type == ManifestNodeType.Menu).ShouldAllBe(menu => menu.ParentCode == "settings");
    }

    [Fact]
    public void The_administration_menus_are_the_ones_the_specification_names()
    {
        var menus = Manifest("administration").Nodes().Where(node => node.Type == ManifestNodeType.Menu).Select(node => node.Name);

        menus.ShouldBe(["Company", "Branch", "User", "Role", "Country", "Financial Management", "Activity Log", "Deleted Records", "Mail Configuration"]);
    }

    [Fact]
    public void Financial_management_is_one_menu_of_the_basic_section_after_the_roles_with_a_page_for_the_years_and_one_for_the_periods()
    {
        var nodes = Manifest("administration").Nodes();

        var menu = nodes.Single(node => node.Code == PermissionCodes.Administration.Basic.FinancialManagement.Menu);
        menu.Type.ShouldBe(ManifestNodeType.Menu);
        menu.Name.ShouldBe("Financial Management");
        menu.ParentCode.ShouldBe("administration.basic");
        nodes.Where(node => node.ParentCode == "administration.basic").Select(node => node.Name).ShouldBe(["Company", "Branch", "User", "Role", "Country", "Financial Management"], "last of the section");

        nodes.Where(node => node.ParentCode == menu.Code).Select(node => (node.Code, node.Name, node.Type)).ShouldBe(
        [
            (PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page, "Financial Year", ManifestNodeType.Page),
            (PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Page, "Financial Period", ManifestNodeType.Page),
        ]);
    }

    [Fact]
    public void The_five_actions_of_the_life_cycle_exist_with_their_names_and_the_financial_set_is_the_records_without_export_and_print_and_those_five()
    {
        var names = PermissionActions.Definitions.ToDictionary(definition => definition.Code, definition => definition.Name);

        names[PermissionActions.Open].ShouldBe("Open");
        names[PermissionActions.Close].ShouldBe("Close");
        names[PermissionActions.Lock].ShouldBe("Lock");
        names[PermissionActions.Reopen].ShouldBe("Reopen");
        names[PermissionActions.ReopenLocked].ShouldBe("Reopen locked");
        PermissionActions.ReopenLocked.ShouldBe("reopen-locked");

        PermissionActions.Definitions.Select(definition => definition.Code).Distinct().Count().ShouldBe(PermissionActions.Definitions.Count, "every action is defined once");
        PermissionActions.Definitions[^1].Code.ShouldBe(PermissionActions.All, "the action that covers every other stays last");

        PermissionActions.Financial.ShouldBe(
            [.. PermissionActions.Records.Where(action => action is not (PermissionActions.Export or PermissionActions.Print)), PermissionActions.Open, PermissionActions.Close, PermissionActions.Lock, PermissionActions.Reopen, PermissionActions.ReopenLocked]);
        PermissionActions.Financial.ShouldNotContain(PermissionActions.Export);
        PermissionActions.Financial.ShouldNotContain(PermissionActions.Print);
    }

    [Fact]
    public void Both_financial_pages_carry_the_usual_record_actions_and_the_five_of_the_life_cycle_and_their_codes_have_constants()
    {
        var codes = Manifest("administration").PermissionCodes();

        foreach (var page in new[] { PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page, PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Page })
        {
            codes.Where(code => code.StartsWith(page + ".", StringComparison.Ordinal)).Select(code => code[(page.Length + 1)..]).ShouldBe(PermissionActions.Financial);
        }

        PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.ReopenLocked.ShouldBe("administration.basic.financial-management.financial-year.reopen-locked");
        PermissionCodes.Administration.Basic.FinancialManagement.FinancialPeriod.Close.ShouldBe("administration.basic.financial-management.financial-period.close");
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
        ["hr"] = "users",
        ["hr.basic"] = "layers",
        ["hr.activity"] = "clock",
        ["hr.report"] = "table",
        ["hr.settings"] = "wrench",
        ["operations"] = "briefcase",
        ["operations.basic"] = "layers",
        ["operations.activity"] = "clock",
        ["operations.report"] = "table",
        ["operations.settings"] = "wrench",
        ["operations.basic.customers"] = "handshake",
        ["operations.basic.supplier-categories"] = "tags",
        ["operations.basic.suppliers"] = "truck",
        ["operations.basic.payment-schedules"] = "calendar-clock",
        ["operations.basic.terms-and-conditions"] = "scroll-text",
        ["operations.basic.document-types"] = "file-text",
        ["operations.basic.rfq-types"] = "tags",
        ["operations.basic.charge-types"] = "tags",
        ["operations.activity.rfqs"] = "file-question",
        ["operations.activity.supplier-quotations"] = "inbox",
        ["operations.activity.price-comparisons"] = "scale",
        ["operations.activity.cost-sheets"] = "wallet",
        ["operations.activity.proposals"] = "file-text",
        ["operations.settings.branch-settings"] = "sliders-horizontal",
        ["operations.settings.rfq-settings"] = "sliders-horizontal",
        ["operations.settings.mail-configuration"] = "mail",
        ["procurement"] = "shopping-cart",
        ["procurement.basic"] = "layers",
        ["procurement.activity"] = "clock",
        ["procurement.report"] = "table",
        ["procurement.settings"] = "wrench",
        ["procurement.basic.items"] = "package",
        ["procurement.basic.product-groups"] = "folder-tree",
        ["procurement.basic.units-of-measure"] = "ruler",
        ["procurement.basic.product-certificates"] = "shield-check",
        ["finance"] = "wallet",
        ["finance.basic"] = "layers",
        ["finance.activity"] = "clock",
        ["finance.report"] = "table",
        ["finance.settings"] = "wrench",
        ["settings"] = "settings",
        ["administration.basic"] = "layers",
        ["administration.activity"] = "clock",
        ["administration.report"] = "table",
        ["administration.settings"] = "wrench",
        ["administration.basic.companies"] = "building",
        ["administration.basic.branches"] = "map-pin",
        ["administration.basic.users"] = "users",
        ["administration.basic.roles"] = "shield-check",
        ["administration.basic.countries"] = "globe",
        ["administration.basic.financial-management"] = "calendar-days",
        ["administration.activity.activity-logs"] = "history",
        ["administration.activity.deleted-records"] = "trash-2",
        ["administration.settings.mail-configuration"] = "mail",
        ["settings.typography"] = "type",
        ["settings.theme"] = "palette",
        ["settings.navbar"] = "panel-top",
        ["settings.sidebar"] = "panel-left",
        ["settings.layout"] = "layout-dashboard",
        ["settings.mail"] = "mail",
        ["settings.login-page"] = "log-in",
        ["settings.organization-defaults"] = "sliders-horizontal",
    };

    private static readonly Dictionary<string, string> Routes = new()
    {
        ["administration.basic.companies.company"] = "/administration/companies",
        ["administration.basic.branches.branch"] = "/administration/branches",
        ["administration.basic.users.user"] = "/administration/users",
        ["administration.basic.roles.role"] = "/administration/roles",
        ["administration.basic.countries.country"] = "/administration/countries",
        ["administration.basic.financial-management.financial-year"] = "/administration/financial-years",
        ["administration.basic.financial-management.financial-period"] = "/administration/financial-periods",
        ["administration.activity.activity-logs.activity-log"] = "/administration/activity-log",
        ["administration.activity.deleted-records.deleted-record"] = "/administration/deleted-records",
        ["administration.settings.mail-configuration.mail-configuration"] = "/administration/mail-configuration",
        ["operations.basic.customers.customer"] = "/operations/customers",
        ["operations.basic.supplier-categories.supplier-category"] = "/operations/supplier-categories",
        ["operations.basic.suppliers.supplier"] = "/operations/suppliers",
        ["operations.basic.payment-schedules.payment-schedule"] = "/operations/payment-schedules",
        ["operations.basic.terms-and-conditions.terms-and-conditions"] = "/operations/terms-and-conditions",
        ["operations.basic.document-types.document-type"] = "/operations/document-types",
        ["operations.basic.rfq-types.rfq-type"] = "/operations/rfq-types",
        ["operations.basic.charge-types.charge-type"] = "/operations/charge-types",
        ["operations.activity.rfqs.rfq"] = "/operations/rfqs",
        ["operations.activity.supplier-quotations.supplier-quotation"] = "/operations/supplier-quotations",
        ["operations.activity.price-comparisons.price-comparison"] = "/operations/price-comparisons",
        ["operations.activity.cost-sheets.cost-sheet"] = "/operations/cost-sheets",
        ["operations.activity.proposals.proposal"] = "/operations/proposals",
        ["operations.settings.branch-settings.branch-settings"] = "/operations/branch-settings",
        ["operations.settings.rfq-settings.rfq-settings"] = "/operations/rfq-settings",
        ["operations.settings.mail-configuration.mail-configuration"] = "/operations/mail-configuration",
        ["procurement.basic.items.item"] = "/procurement/items",
        ["procurement.basic.product-groups.product-group"] = "/procurement/product-groups",
        ["procurement.basic.units-of-measure.unit-of-measure"] = "/procurement/units-of-measure",
        ["procurement.basic.product-certificates.product-certificate"] = "/procurement/product-certificates",
        ["settings.typography.typography"] = "/settings/typography",
        ["settings.theme.theme"] = "/settings/theme",
        ["settings.navbar.navbar"] = "/settings/navbar",
        ["settings.sidebar.sidebar"] = "/settings/sidebar",
        ["settings.layout.layout"] = "/settings/layout",
        ["settings.mail.mail"] = "/settings/mail",
        ["settings.login-page.login-page"] = "/settings/login-page",
        ["settings.organization-defaults.organization-defaults"] = "/settings/organization-defaults",
    };

    private static List<ManifestNode> AllNodes() => [.. PermissionManifests.All.SelectMany(manifest => manifest.Nodes())];

    [Fact]
    public void Every_module_section_and_menu_has_the_icon_the_specification_names_and_no_page_has_one()
    {
        var withIcon = AllNodes().Where(node => node.Icon is not null).ToDictionary(node => node.Code, node => node.Icon!);

        withIcon.ShouldBe(Icons, ignoreOrder: true);
        AllNodes().Where(node => node.Type is ManifestNodeType.Module or ManifestNodeType.Section or ManifestNodeType.Menu).ShouldAllBe(node => node.Icon != null);
        AllNodes().Where(node => node.Type is ManifestNodeType.Page).ShouldAllBe(node => node.Icon == null);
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
        // A user's access and a role's permissions open inside the user's and the role's record (docs/adr/0015), and an RFQ's principal documents inside the RFQ's window (docs/adr/0059):
        // permissions to give apart, not places to go.
        AllNodes().Where(node => node.Type == ManifestNodeType.Page && node.Route is null).Select(node => node.Code).Order().ToList().ShouldBe(
            [PermissionCodes.Administration.Basic.Roles.Permissions.Page, PermissionCodes.Administration.Basic.Users.Access.Page, PermissionCodes.Operations.Activity.Rfqs.PrincipalDocuments.Page]);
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
        string[] personal = ["typography", "theme", "navbar", "sidebar", "layout", "mail"];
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
        PermissionManifests.All.Select(manifest => manifest.ModuleCode).ShouldBe(["administration", "hr", "operations", "procurement", "finance", "settings"]);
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
    public void Every_permission_of_the_operations_module_has_a_constant()
    {
        var constants = ConstantsIn(typeof(PermissionCodes)).ToHashSet();

        Manifest("operations").PermissionCodes().Where(code => !constants.Contains(code)).ShouldBeEmpty();
    }

    [Fact]
    public void Every_permission_of_the_procurement_module_has_a_constant()
    {
        var constants = ConstantsIn(typeof(PermissionCodes)).ToHashSet();

        Manifest("procurement").PermissionCodes().Where(code => !constants.Contains(code)).ShouldBeEmpty();
    }

    [Fact]
    public void The_engines_all_actions_code_is_the_contracts_one()
    {
        ActionCodes.All.ShouldBe(PermissionActions.All);
    }
}
