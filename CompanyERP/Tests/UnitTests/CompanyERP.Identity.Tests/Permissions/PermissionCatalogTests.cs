using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Application.Permissions;
using CompanyERP.Identity.Domain.Authorization;

namespace CompanyERP.Identity.Tests.Permissions;

/// <summary>
/// The catalog the permission matrix is built from: which nodes are really switched on, which actions mean something on each, and the order they are listed in. On the real
/// manifests, so the tree the tests look at is the tree the platform has.
/// </summary>
public sealed class PermissionCatalogTests
{
    private const string Administration = PermissionCodes.Administration.Module;
    private const string Basic = PermissionCodes.Administration.Basic.Section;
    private const string Report = "administration.report";
    private const string CompanyMenu = PermissionCodes.Administration.Basic.Companies.Menu;
    private const string CompanyPage = PermissionCodes.Administration.Basic.Companies.Company.Page;
    private const string YearPage = PermissionCodes.Administration.Basic.FinancialManagement.FinancialYear.Page;

    private static readonly TestCatalog Real = TestCatalog.Real();

    private static CatalogNodeView Node(PermissionCatalog catalog, string code) => catalog.Nodes.Single(node => node.Code == code);

    // --- what is switched on -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_node_is_live_only_when_it_and_everything_above_it_is_switched_on()
    {
        var off = Real.WithNodeOff(Basic);

        off.Index.IsLive(off.Id(Administration)).ShouldBeTrue();
        off.Index.IsLive(off.Id(Basic)).ShouldBeFalse();
        off.Index.IsLive(off.Id(CompanyMenu)).ShouldBeFalse("a node beneath a switched-off one is switched off with it");
        off.Index.IsLive(off.Id(CompanyPage)).ShouldBeFalse();
        off.Index.IsLive(off.Id("administration.activity")).ShouldBeTrue("a sibling is not affected");
        off.Index.IsLive(123456).ShouldBeFalse("a node that is not there is not live");
    }

    [Fact]
    public void An_action_means_something_on_a_node_when_a_live_page_beneath_it_has_it_and_all_is_always_offered_on_a_live_node()
    {
        var index = Real.Index;

        index.ActionsOn(Real.Id(CompanyPage)).Order().ShouldBe(["all", "create", "delete", "edit", "export", "print", "restore", "view"]);
        index.ActionsOn(Real.Id(CompanyMenu)).ShouldBe(index.ActionsOn(Real.Id(CompanyPage)), ignoreOrder: true, customMessage: "a menu with one page offers that page's actions");

        var basic = index.ActionsOn(Real.Id(Basic));
        basic.ShouldContain("reopen-locked", "the union of every page beneath it, the financial ones included");
        basic.ShouldContain("view");
        basic.ShouldNotContain("approve", "no page of the section has it");

        index.ActionsOn(Real.Id(Report)).Order().ToList().ShouldBe(["all"], customMessage: "a section with no page yet still offers all, which will cover the pages it will hold");
        index.ActionsOn(Real.Id(YearPage)).ShouldContain("reopen-locked");
        index.ActionsOn(Real.Id(PermissionCodes.Administration.Basic.Users.Access.Page)).Order().ShouldBe(["all", "edit", "view"]);
    }

    [Fact]
    public void Validity_follows_the_actions_and_nothing_is_valid_on_a_node_that_is_switched_off()
    {
        var index = Real.Index;
        var company = Real.Id(CompanyPage);

        index.IsValid(company, "view").ShouldBeTrue();
        index.IsValid(company, "all").ShouldBeTrue();
        index.IsValid(company, "reopen").ShouldBeFalse("a company has no life cycle");
        index.IsValid(company, "no-such-action").ShouldBeFalse();
        index.IsValid(Real.Id(Report), "view").ShouldBeFalse("nothing beneath the section has it yet");

        var off = Real.WithNodeOff(CompanyMenu);
        off.Index.IsValid(off.Id(CompanyPage), "view").ShouldBeFalse();
        off.Index.IsValid(off.Id(CompanyPage), "all").ShouldBeFalse();
        off.Index.ActionsOn(off.Id(CompanyPage)).ShouldBeEmpty();
    }

    [Fact]
    public void A_permission_switched_off_is_not_an_action_of_its_page_but_is_still_listed_when_what_is_off_is_asked_for()
    {
        var off = Real.WithPermissionOff(PermissionCodes.Administration.Basic.Companies.Company.Export);

        off.Index.IsValid(off.Id(CompanyPage), "export").ShouldBeFalse();
        off.Index.EveryActionOn(off.Id(CompanyPage)).ShouldContain("export");
        off.Index.ActionsOn(off.Id(Basic)).ShouldContain("export", "the other pages of the section still have it");
    }

    [Fact]
    public void A_page_added_later_adds_its_actions_to_every_node_above_it()
    {
        var added = Real.WithPage(CompanyMenu, "audit", "Company audit", "view", "approve");

        added.Index.ActionsOn(added.Id(CompanyMenu)).ShouldContain("approve");
        added.Index.ActionsOn(added.Id(Administration)).ShouldContain("approve");
        Real.Index.ActionsOn(Real.Id(Administration)).ShouldNotContain("approve", "the catalog as it was is not changed by building another");
    }

    // --- the order of the menu -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_nodes_are_in_the_order_of_the_menu_business_modules_first_and_every_node_after_its_parent()
    {
        var nodes = Real.Index.NodesInMenuOrder;

        nodes.Select(node => node.Code).Take(4).ShouldBe([Administration, Basic, CompanyMenu, CompanyPage]);
        nodes.Single(node => node.Code == "settings").ShouldBe(nodes.Last(node => node.Type == NodeType.Module));
        nodes.ToList().FindIndex(node => node.Code == "settings").ShouldBeGreaterThan(nodes.ToList().FindIndex(node => node.Code == "administration.activity.activity-logs.activity-log"));

        foreach (var node in nodes.Where(node => node.ParentId is not null))
        {
            Real.Index.PositionOf(node.ParentId!.Value).ShouldBeLessThan(Real.Index.PositionOf(node.Id), node.Code);
        }

        nodes.Count.ShouldBe(PermissionManifests.All.Sum(manifest => manifest.Nodes().Count), "every node of every module is listed once");
    }

    [Fact]
    public void A_system_module_is_listed_after_the_business_modules_whatever_its_sort_order()
    {
        // Settings first in the manifests, Administration second: the menu still shows the business module first.
        var swapped = TestCatalog.Of([PermissionManifests.Settings, PermissionManifests.Administration]);

        swapped.Index.NodesInMenuOrder.Where(node => node.Type == NodeType.Module).Select(node => node.Code).ShouldBe(["administration", "settings"]);
    }

    [Fact]
    public void Inside_a_node_the_children_are_in_their_sort_order()
    {
        Real.Index.NodesInMenuOrder.Where(node => node.ParentId == Real.Id(Basic)).Select(node => node.Name).ShouldBe(["Company", "Branch", "User", "Role", "Country", "Financial Management"]);
        Real.Index.NodesInMenuOrder.Where(node => node.ParentId == Real.Id(Administration)).Select(node => node.Name).ShouldBe(["Basic", "Activity", "Report", "Settings"]);
    }

    [Fact]
    public void Actions_are_in_the_order_they_are_offered_and_all_is_last()
    {
        Real.Index.Actions.Select(action => action.Code).Last().ShouldBe("all");
        Real.Index.OrderOf("view").ShouldBeLessThan(Real.Index.OrderOf("create"));
        Real.Index.OrderOf("reopen").ShouldBeLessThan(Real.Index.OrderOf("reopen-locked"));
        Real.Index.OrderOf("reopen-locked").ShouldBeLessThan(Real.Index.OrderOf("all"));
        Real.Index.OrderOf("nothing").ShouldBe(int.MaxValue);
    }

    // --- the catalog as it is given to the screens -----------------------------------------------------------------------------------

    [Fact]
    public void The_catalog_lists_every_node_with_its_type_parent_and_actions_in_the_order_of_the_menu()
    {
        var catalog = PermissionCatalogBuilder.Build(Real.Index, includeInactive: false);

        catalog.Nodes.Select(node => node.Code).ShouldBe(Real.Index.NodesInMenuOrder.Select(node => node.Code));
        Node(catalog, Administration).Type.ShouldBe("module");
        Node(catalog, Administration).ParentCode.ShouldBeNull();
        Node(catalog, Basic).Type.ShouldBe("section");
        Node(catalog, Basic).ParentCode.ShouldBe(Administration);
        Node(catalog, CompanyMenu).Type.ShouldBe("menu");
        Node(catalog, CompanyPage).Type.ShouldBe("page");
        Node(catalog, CompanyPage).ParentCode.ShouldBe(CompanyMenu);
        Node(catalog, CompanyPage).Name.ShouldBe("Company");
        catalog.Nodes.ShouldAllBe(node => node.IsActive);
    }

    [Fact]
    public void The_actions_of_a_node_are_in_the_order_they_are_offered_and_include_all()
    {
        var catalog = PermissionCatalogBuilder.Build(Real.Index, includeInactive: false);

        Node(catalog, CompanyPage).Actions.ShouldBe(["view", "create", "edit", "delete", "restore", "export", "print", "all"]);
        Node(catalog, YearPage).Actions.ShouldBe(["view", "create", "edit", "delete", "restore", "open", "close", "lock", "reopen", "reopen-locked", "all"]);
        Node(catalog, Report).Actions.ShouldBe(["all"]);
        catalog.Nodes.ShouldAllBe(node => node.Actions.Contains("all"), "all is always offered");
    }

    [Fact]
    public void The_actions_to_offer_are_those_some_node_offers_with_all_last_and_a_column_nobody_can_tick_is_left_out()
    {
        var catalog = PermissionCatalogBuilder.Build(Real.Index, includeInactive: false);

        catalog.Actions.Select(action => action.Code).ShouldBe(["view", "create", "edit", "delete", "restore", "export", "print", "open", "close", "lock", "reopen", "reopen-locked", "send", "finalise", "all"]);
        catalog.Actions.Single(action => action.Code == "reopen-locked").Name.ShouldBe("Reopen locked");
        catalog.Actions.Single(action => action.Code == "send").Name.ShouldBe("Send");
        catalog.Actions.Single(action => action.Code == "finalise").Name.ShouldBe("Finalise");
        catalog.Actions.Single(action => action.Code == "all").Name.ShouldBe("All actions");
        catalog.Actions.Select(action => action.Code).ShouldNotContain("approve");
    }

    [Fact]
    public void A_node_that_is_switched_off_is_left_out_with_everything_beneath_it_unless_asked_for_and_then_it_says_so()
    {
        var off = Real.WithNodeOff(CompanyMenu);

        var without = PermissionCatalogBuilder.Build(off.Index, includeInactive: false);
        without.Nodes.Select(node => node.Code).ShouldNotContain(CompanyMenu);
        without.Nodes.Select(node => node.Code).ShouldNotContain(CompanyPage);
        without.Nodes.ShouldContain(node => node.Code == PermissionCodes.Administration.Basic.Branches.Menu);

        var with = PermissionCatalogBuilder.Build(off.Index, includeInactive: true);
        Node(with, CompanyMenu).IsActive.ShouldBeFalse();
        Node(with, CompanyPage).IsActive.ShouldBeFalse("it is switched off with the menu above it");
        Node(with, CompanyPage).Actions.ShouldContain("view", "what is switched off still says what it would offer");
        Node(with, Administration).IsActive.ShouldBeTrue();
        with.Nodes.Select(node => node.Code).ShouldBe(off.Index.NodesInMenuOrder.Select(node => node.Code), "nothing else changes about the order");
    }

    [Fact]
    public void A_permission_that_is_switched_off_is_not_offered_unless_what_is_off_is_asked_for()
    {
        var off = Real.WithPermissionOff(PermissionCodes.Administration.Basic.Companies.Company.Print);

        Node(PermissionCatalogBuilder.Build(off.Index, includeInactive: false), CompanyPage).Actions.ShouldNotContain("print");
        Node(PermissionCatalogBuilder.Build(off.Index, includeInactive: true), CompanyPage).Actions.ShouldContain("print");
    }

    [Fact]
    public void A_catalog_with_no_modules_is_empty_and_offers_only_all()
    {
        var empty = TestCatalog.Of([]);

        var catalog = PermissionCatalogBuilder.Build(empty.Index, includeInactive: false);

        catalog.Nodes.ShouldBeEmpty();
        catalog.Actions.Select(action => action.Code).ShouldBe(["all"]);
    }
}
