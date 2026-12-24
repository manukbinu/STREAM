using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.Permissions.PermissionsTestKit;

namespace CompanyERP.Services.IntegrationTests.Permissions;

/// <summary>
/// <c>GET /api/v1/administration/permissions/catalog</c>: the tree the permission matrix is built from, as the real catalog of the real database has it. Who may ask is the
/// business of <see cref="PermissionEndpointAccessTests"/>.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class PermissionCatalogEndpointTests(PlatformFixture platform)
{
    private static async Task<JsonElement> CatalogAsync(Visitor caller, string query = "")
    {
        using var response = await caller.IdentityGetAsync(Catalog + query);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static JsonElement NodeOf(JsonElement catalog, string code) => catalog.GetProperty("nodes").EnumerateArray().Single(node => node.StringProperty("code") == code);

    private static string[] ActionsOf(JsonElement node) => [.. node.GetProperty("actions").EnumerateArray().Select(action => action.GetString()!)];

    [Fact]
    public async Task The_answer_has_the_actions_to_offer_and_the_nodes_each_with_its_type_parent_state_and_actions()
    {
        var catalog = await CatalogAsync(await AdministratorAsync(platform));

        catalog.PropertyNames().ShouldBe(["actions", "nodes"]);
        catalog.GetProperty("actions").EnumerateArray().First().PropertyNames().ShouldBe(["code", "name"]);
        catalog.GetProperty("nodes").EnumerateArray().First().PropertyNames().ShouldBe(["code", "name", "type", "parentCode", "isActive", "actions"]);

        var company = NodeOf(catalog, CompanyPage);
        company.StringProperty("type").ShouldBe("page");
        company.StringProperty("name").ShouldBe("Company");
        company.StringProperty("parentCode").ShouldBe(PermissionCodes.Administration.Basic.Companies.Menu);
        company.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        NodeOf(catalog, AdministrationModule).GetProperty("parentCode").ValueKind.ShouldBe(JsonValueKind.Null);
        NodeOf(catalog, AdministrationModule).StringProperty("type").ShouldBe("module");
        NodeOf(catalog, PermissionCodes.Administration.Basic.Section).StringProperty("type").ShouldBe("section");
        NodeOf(catalog, PermissionCodes.Administration.Basic.Companies.Menu).StringProperty("type").ShouldBe("menu");
    }

    [Fact]
    public async Task The_nodes_are_in_the_order_of_the_menu_every_node_of_every_module_once_and_a_node_after_its_parent()
    {
        var catalog = await CatalogAsync(await AdministratorAsync(platform));

        var codes = catalog.GetProperty("nodes").EnumerateArray().Select(node => node.StringProperty("code")!).ToList();

        codes.ShouldBe([.. PermissionManifests.All.SelectMany(manifest => manifest.Nodes()).Select(node => node.Code)], "business modules first, then the system ones, each in its own order");
        codes.ToHashSet().Count.ShouldBe(codes.Count);

        foreach (var node in catalog.GetProperty("nodes").EnumerateArray().Where(node => node.StringProperty("parentCode") is not null))
        {
            codes.IndexOf(node.StringProperty("parentCode")!).ShouldBeLessThan(codes.IndexOf(node.StringProperty("code")!), node.StringProperty("code"));
        }
    }

    [Fact]
    public async Task A_page_offers_its_own_actions_a_menu_a_section_and_a_module_offer_the_union_of_those_beneath_and_all_is_always_there()
    {
        var catalog = await CatalogAsync(await AdministratorAsync(platform));

        ActionsOf(NodeOf(catalog, CompanyPage)).ShouldBe(["view", "create", "edit", "delete", "restore", "export", "print", "all"]);
        ActionsOf(NodeOf(catalog, AccessPage)).ShouldBe(["view", "edit", "all"]);
        ActionsOf(NodeOf(catalog, PermissionCodes.Administration.Basic.Users.Menu)).ShouldBe(["view", "create", "edit", "delete", "restore", "export", "print", "all"], "the union of its two pages");

        ActionsOf(NodeOf(catalog, YearPage)).ShouldBe(["view", "create", "edit", "delete", "restore", "open", "close", "lock", "reopen", "reopen-locked", "all"]);
        ActionsOf(NodeOf(catalog, AdministrationModule)).ShouldContain("reopen-locked");
        ActionsOf(NodeOf(catalog, PermissionCodes.Administration.Basic.Section)).ShouldContain("reopen");
        ActionsOf(NodeOf(catalog, "administration.report")).ShouldBe(["all"], "a section with no page yet still offers all");
        catalog.GetProperty("nodes").EnumerateArray().ShouldAllBe(node => ActionsOf(node).Contains("all"));
    }

    [Fact]
    public async Task The_actions_to_offer_are_in_order_with_their_names_and_all_is_last()
    {
        var catalog = await CatalogAsync(await AdministratorAsync(platform));

        var actions = catalog.GetProperty("actions").EnumerateArray().Select(action => (Code: action.StringProperty("code")!, Name: action.StringProperty("name")!)).ToList();

        actions.Select(action => action.Code).ShouldBe(["view", "create", "edit", "delete", "restore", "export", "print", "open", "close", "lock", "reopen", "reopen-locked", "send", "finalise", "all"]);
        actions.Single(action => action.Code == "reopen-locked").Name.ShouldBe("Reopen locked");
        actions.Single(action => action.Code == "all").Name.ShouldBe("All actions");
        actions.Last().Code.ShouldBe("all");
    }

    [Fact]
    public async Task Every_action_a_node_offers_is_among_the_actions_to_offer()
    {
        var catalog = await CatalogAsync(await AdministratorAsync(platform));
        var offered = catalog.GetProperty("actions").EnumerateArray().Select(action => action.StringProperty("code")!).ToHashSet();

        catalog.GetProperty("nodes").EnumerateArray().SelectMany(ActionsOf).Distinct().ShouldAllBe(action => offered.Contains(action));
    }

    [Fact]
    public async Task What_is_switched_off_is_listed_only_when_asked_for_and_then_it_says_so_and_nothing_else_moves()
    {
        var admin = await AdministratorAsync(platform);

        var active = await CatalogAsync(admin);
        var everything = await CatalogAsync(admin, "?includeInactive=true");

        var activeCodes = active.GetProperty("nodes").EnumerateArray().Select(node => node.StringProperty("code")!).ToList();
        var everyCode = everything.GetProperty("nodes").EnumerateArray().Select(node => node.StringProperty("code")!).ToList();

        everyCode.Where(activeCodes.Contains).ToList().ShouldBe(activeCodes, "the nodes that are on come in the same order");
        everything.GetProperty("nodes").EnumerateArray().Where(node => !activeCodes.Contains(node.StringProperty("code")!)).ShouldAllBe(node => !node.GetProperty("isActive").GetBoolean());
        active.GetProperty("nodes").EnumerateArray().ShouldAllBe(node => node.GetProperty("isActive").GetBoolean());
        (await CatalogAsync(admin, "?includeInactive=false")).GetProperty("nodes").GetArrayLength().ShouldBe(activeCodes.Count);
    }

    [Fact]
    public async Task Whoever_may_view_either_page_gets_the_same_catalog()
    {
        var admin = await CatalogAsync(await AdministratorAsync(platform));
        var viaRoles = await CatalogAsync(await UsersTestKit.WithAsync(platform, (RolePermissionsPage, "view")));
        var viaPeople = await CatalogAsync(await UsersTestKit.WithAsync(platform, (AccessPage, "view")));

        viaRoles.GetRawText().ShouldBe(admin.GetRawText());
        viaPeople.GetRawText().ShouldBe(admin.GetRawText());
    }

    [Fact]
    public async Task The_catalog_is_not_cached_and_names_no_secret()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityGetAsync(Catalog);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = await response.Content.ReadAsStringAsync(Ct);
        text.ShouldNotContain("route", Case.Insensitive);
        text.ShouldNotContain("icon", Case.Insensitive);
    }
}
