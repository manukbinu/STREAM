using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>GET /api/v1/me/navigation</c> through real HTTP, a real sign-in and the real catalog in the test database: the menu is what the person's
/// permissions allow, and it follows them when they change.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class NavigationTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/me/navigation";

    private IServiceProvider Identity => platform.Identity.Services;

    private const string DashboardLine = "dashboard [menu] icon=house route=/";

    private static readonly string[] PersonalMenus =
    [
        "  settings.typography [menu] icon=type route=/settings/typography",
        "  settings.theme [menu] icon=palette route=/settings/theme",
        "  settings.navbar [menu] icon=panel-top route=/settings/navbar",
        "  settings.sidebar [menu] icon=panel-left route=/settings/sidebar",
        "  settings.layout [menu] icon=layout-dashboard route=/settings/layout",
        "  settings.mail [menu] icon=mail route=/settings/mail",
    ];

    /// <summary>A module that has no menu yet, as the menu shows it: its four standard sections with nothing in them.</summary>
    private static string[] EmptyModule(string code, string icon) =>
    [
        $"{code} [module] icon={icon} route=-",
        $"  {code}.basic [section] icon=layers route=-",
        $"  {code}.activity [section] icon=clock route=-",
        $"  {code}.report [section] icon=table route=-",
        $"  {code}.settings [section] icon=wrench route=-",
    ];

    /// <summary>One line per item, indented by depth: code, kind, icon and route.</summary>
    private static List<string> Outline(JsonElement items, int depth = 0)
    {
        var lines = new List<string>();
        foreach (var item in items.EnumerateArray())
        {
            lines.Add($"{new string(' ', depth * 2)}{item.StringProperty("code")} [{item.StringProperty("kind")}] icon={item.StringProperty("icon") ?? "-"} route={item.StringProperty("route") ?? "-"}");
            lines.AddRange(Outline(item.GetProperty("items"), depth + 1));
        }

        return lines;
    }

    private static async Task<(List<string> Lines, long Version, JsonElement Body)> MenuAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, response.Describe());
        var body = await response.ReadJsonAsync();
        return (Outline(body.GetProperty("modules")), body.GetProperty("version").GetInt64(), body);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) => (await response.ReadJsonAsync()).StringProperty("code");

    // --- who sees what ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_system_administrator_sees_every_page_of_every_module_in_order()
    {
        var visitor = await Visitor.SignInAsync(platform, roleCodes: "system-administrator");

        var (lines, _, _) = await MenuAsync(await visitor.AtIdentityAsync(Url));

        lines.ShouldBe(
        [
            DashboardLine,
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
            .. EmptyModule("hr", "users"),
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
            .. EmptyModule("finance", "wallet"),
            "settings [module] icon=settings route=-",
            .. PersonalMenus,
            "  settings.login-page [menu] icon=log-in route=/settings/login-page",
            "  settings.organization-defaults [menu] icon=sliders-horizontal route=/settings/organization-defaults",
        ]);
    }

    [Fact]
    public async Task Someone_who_has_been_given_nothing_sees_only_the_personal_settings()
    {
        var visitor = await Visitor.SignInAsync(platform);

        var (lines, _, _) = await MenuAsync(await visitor.AtIdentityAsync(Url));

        lines.ShouldBe([DashboardLine, "settings [module] icon=settings route=-", .. PersonalMenus]);
    }

    [Fact]
    public async Task Someone_whose_role_grants_one_view_sees_that_page_and_the_personal_settings()
    {
        var role = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Basic.Companies.Company.Page, "view"));
        var visitor = await Visitor.SignInAsync(platform, roleCodes: role);

        var (lines, _, _) = await MenuAsync(await visitor.AtIdentityAsync(Url));

        lines.ShouldBe(
        [
            DashboardLine,
            "administration [module] icon=building-2 route=-",
            "  administration.basic [section] icon=layers route=-",
            "    administration.basic.companies [menu] icon=building route=/administration/companies",
            "  administration.report [section] icon=table route=-",
            "settings [module] icon=settings route=-",
            .. PersonalMenus,
        ]);
    }

    [Fact]
    public async Task A_grant_to_create_does_not_show_a_page_only_the_right_to_view_it_does()
    {
        var role = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Basic.Companies.Company.Page, "create"));
        var visitor = await Visitor.SignInAsync(platform, roleCodes: role);

        var (lines, _, _) = await MenuAsync(await visitor.AtIdentityAsync(Url));

        lines.ShouldNotContain(line => line.Contains("administration", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_grant_on_a_whole_menu_shows_its_page_and_a_direct_denial_takes_it_away()
    {
        var role = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Basic.Users.Menu, "view"));
        var visitor = await Visitor.SignInAsync(platform, roleCodes: role);

        // The access page is a tab of the user record, not a place to go: the menu has one entry, the user page.
        var (granted, _, _) = await MenuAsync(await visitor.AtIdentityAsync(Url));
        granted.ShouldContain("    administration.basic.users [menu] icon=users route=/administration/users");
        granted.ShouldNotContain(line => line.Contains("users.access", StringComparison.Ordinal));

        await TestAccounts.RuleAsync(Identity, visitor.User.Id, PermissionCodes.Administration.Basic.Users.User.Page, "view", PermissionEffect.Deny);

        var (lines, _, _) = await MenuAsync(await visitor.AtIdentityAsync(Url));
        lines.ShouldNotContain(line => line.Contains("administration.basic.users", StringComparison.Ordinal), "the only page that can be opened was denied");
    }

    [Fact]
    public async Task A_direct_grant_with_no_role_is_enough()
    {
        var visitor = await Visitor.SignInAsync(platform);
        await TestAccounts.RuleAsync(Identity, visitor.User.Id, PermissionCodes.Administration.Basic.Branches.Branch.Page, "view", PermissionEffect.Grant);

        (await MenuAsync(await visitor.AtIdentityAsync(Url))).Lines.ShouldContain("    administration.basic.branches [menu] icon=map-pin route=/administration/branches");
    }

    [Fact]
    public async Task A_module_with_no_page_yet_is_shown_to_whoever_is_granted_it_and_a_direct_denial_takes_it_away()
    {
        var role = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Hr.Module, ActionCodes.All));
        var visitor = await Visitor.SignInAsync(platform, roleCodes: role);

        var (lines, _, _) = await MenuAsync(await visitor.AtIdentityAsync(Url));

        lines.ShouldBe([DashboardLine, .. EmptyModule("hr", "users"), "settings [module] icon=settings route=-", .. PersonalMenus]);

        await TestAccounts.RuleAsync(Identity, visitor.User.Id, PermissionCodes.Hr.Module, ActionCodes.All, PermissionEffect.Deny);

        (await MenuAsync(await visitor.AtIdentityAsync(Url))).Lines.ShouldBe([DashboardLine, "settings [module] icon=settings route=-", .. PersonalMenus]);
    }

    // --- it follows the permissions ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_menu_follows_a_change_of_permissions_on_the_next_request_and_its_version_moves()
    {
        var visitor = await Visitor.SignInAsync(platform);
        var before = await MenuAsync(await visitor.AtIdentityAsync(Url));
        before.Lines.ShouldNotContain(line => line.Contains("administration", StringComparison.Ordinal));

        var role = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Module, ActionCodes.All));
        await TestAccounts.AssignRoleAsync(Identity, visitor.User.Id, role);

        var during = await MenuAsync(await visitor.AtIdentityAsync(Url));
        during.Lines.ShouldContain("administration [module] icon=building-2 route=-");
        during.Version.ShouldBeGreaterThan(before.Version);

        await TestAccounts.RemoveRoleAsync(Identity, visitor.User.Id, role);

        var after = await MenuAsync(await visitor.AtIdentityAsync(Url));
        after.Lines.ShouldBe(before.Lines);
        after.Version.ShouldBeGreaterThan(during.Version);
    }

    [Fact]
    public async Task A_role_that_is_switched_off_stops_showing_its_pages()
    {
        var role = await TestAccounts.CreateRoleAsync(Identity, (PermissionCodes.Administration.Basic.Companies.Company.Page, "view"));
        var visitor = await Visitor.SignInAsync(platform, roleCodes: role);
        (await MenuAsync(await visitor.AtIdentityAsync(Url))).Lines.ShouldContain("    administration.basic.companies [menu] icon=building route=/administration/companies");

        await TestAccounts.SetRoleActiveAsync(Identity, role, active: false);

        (await MenuAsync(await visitor.AtIdentityAsync(Url))).Lines.ShouldNotContain(line => line.Contains("companies", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_page_that_is_switched_off_in_the_catalog_disappears_for_everyone_and_returns_when_it_is_switched_on()
    {
        var administrator = await Visitor.SignInAsync(platform, roleCodes: "system-administrator");
        var personal = await Visitor.SignInAsync(platform);
        (await MenuAsync(await administrator.AtIdentityAsync(Url))).Lines.ShouldContain("    administration.basic.companies [menu] icon=building route=/administration/companies");
        (await MenuAsync(await personal.AtIdentityAsync(Url))).Lines.ShouldContain("  settings.theme [menu] icon=palette route=/settings/theme");

        try
        {
            await SwitchOffAsync("administration.basic.companies.company");
            await SwitchOffAsync("settings.theme");

            var (adminLines, _, _) = await MenuAsync(await administrator.AtIdentityAsync(Url));
            adminLines.ShouldNotContain(line => line.Contains("companies", StringComparison.Ordinal), "a page that is off is not shown, even to someone who holds everything");
            adminLines.ShouldNotContain(line => line.Contains("settings.theme", StringComparison.Ordinal));
            adminLines.ShouldContain("    administration.basic.branches [menu] icon=map-pin route=/administration/branches", "its neighbours are untouched");

            (await MenuAsync(await personal.AtIdentityAsync(Url))).Lines.ShouldNotContain(line => line.Contains("settings.theme", StringComparison.Ordinal), "nor a personal page whose menu is off");
        }
        finally
        {
            // The sync is what puts the catalog right, as it does at every migration.
            await using var scope = Identity.CreateAsyncScope();
            await IdentitySeed.SyncCatalogAsync(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), PermissionManifests.All, Ct);
        }

        (await MenuAsync(await administrator.AtIdentityAsync(Url))).Lines.ShouldContain("    administration.basic.companies [menu] icon=building route=/administration/companies");
        (await MenuAsync(await personal.AtIdentityAsync(Url))).Lines.ShouldContain("  settings.theme [menu] icon=palette route=/settings/theme");
    }

    private async Task SwitchOffAsync(string code)
    {
        await using var scope = Identity.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        (await db.PermissionNodes.SingleAsync(candidate => candidate.Code == code, Ct)).Deactivate();
        await db.SaveChangesAsync(Ct);
    }

    // --- the answer ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_answer_has_the_agreed_shape_is_never_stored_and_carries_the_version_of_the_permissions()
    {
        var visitor = await Visitor.SignInAsync(platform, roleCodes: "system-administrator");

        using var response = await visitor.AtIdentityAsync(Url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        response.Headers.GetValues("Cache-Control").Single().ShouldBe("no-store");

        var body = await response.ReadJsonAsync();
        body.PropertyNames().ShouldBe(["version", "modules"]);
        body.GetProperty("version").GetInt64().ShouldBe(long.Parse(response.Headers.GetValues("X-Authz-Version").Single(), CultureInfo.InvariantCulture), "the number the application also reads from every response");

        var items = new List<JsonElement>();
        void Collect(JsonElement list)
        {
            foreach (var item in list.EnumerateArray())
            {
                items.Add(item);
                Collect(item.GetProperty("items"));
            }
        }

        Collect(body.GetProperty("modules"));

        items.Count.ShouldBe(66, "the dashboard, 6 modules, 20 sections (Administration's Report, Operations' Report, Procurement's Activity, Report and Settings, and all those of HR and Finance have no menus yet and show as to be defined), 37 menus and the 2 pages of the one menu that has two to show: the access and permissions pages are tabs of a record, not entries");
        items.ShouldAllBe(item => item.PropertyNames().SequenceEqual(new[] { "code", "name", "kind", "icon", "route", "items" }));
        items.Select(item => item.StringProperty("kind")).Distinct().Order().ShouldBe(["menu", "module", "page", "section"]);
        items.Where(item => item.StringProperty("kind") == "page").Select(item => item.StringProperty("route")).ShouldBe(["/administration/financial-years", "/administration/financial-periods"], "a menu with several pages shows them as its children");
        items.ShouldAllBe(item => item.StringProperty("name") != null && item.GetProperty("items").ValueKind == JsonValueKind.Array);
        items.ShouldNotContain(item => item.StringProperty("code")!.Contains("logout", StringComparison.OrdinalIgnoreCase) || item.StringProperty("name")!.Contains("sign out", StringComparison.OrdinalIgnoreCase), "signing out is added by the application");
    }

    [Fact]
    public async Task The_names_are_the_ones_the_catalog_gives_them()
    {
        var visitor = await Visitor.SignInAsync(platform, roleCodes: "system-administrator");

        var body = (await MenuAsync(await visitor.AtIdentityAsync(Url))).Body;
        var administration = body.GetProperty("modules")[1];
        var basic = administration.GetProperty("items")[0];
        var users = basic.GetProperty("items")[2];

        administration.StringProperty("name").ShouldBe("Administration");
        basic.StringProperty("name").ShouldBe("Basic");
        users.StringProperty("name").ShouldBe("User");
        users.StringProperty("route").ShouldBe("/administration/users");
        users.GetProperty("items").GetArrayLength().ShouldBe(0, "a menu with one page to open is that page");
        body.GetProperty("modules").EnumerateArray().Select(module => module.StringProperty("name")).ShouldBe(["Dashboard", "Administration", "HR", "Operations", "Procurement", "Finance", "Settings"]);
    }

    // --- who may ask ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Without_signing_in_it_is_a_401_the_application_can_recognise()
    {
        using var response = await platform.Identity.CreateClient().GetAsync(Url, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.unauthenticated");
    }

    [Fact]
    public async Task While_a_password_change_is_still_required_the_menu_is_refused_but_who_am_i_is_not()
    {
        var visitor = await Visitor.SignInAsync(platform, mustChangePassword: true, "system-administrator");

        using (var menu = await visitor.AtIdentityAsync(Url))
        {
            menu.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(menu)).ShouldBe("auth.password_change_required");
        }

        using var me = await visitor.AtIdentityAsync("/api/v1/me");
        me.StatusCode.ShouldBe(HttpStatusCode.OK, "the one place a person with a pending change can see who they are");
    }

    [Fact]
    public async Task Once_the_password_is_changed_the_menu_opens()
    {
        var visitor = await Visitor.SignInAsync(platform, mustChangePassword: true);
        (await visitor.AtIdentityAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using (var change = await visitor.Identity.PostAsync("/api/v1/auth/change-password", new { currentPassword = visitor.User.Password, newPassword = "chosen-for-the-menu-test-1" }))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        // The change ended the other sessions and kept this one.
        (await MenuAsync(await visitor.AtIdentityAsync(Url))).Lines.ShouldBe([DashboardLine, "settings [module] icon=settings route=-", .. PersonalMenus]);
    }

    [Fact]
    public async Task An_expired_or_forged_token_is_refused_like_for_any_other_endpoint()
    {
        using var response = await platform.Identity.CreateClient().SendAsync(
            new HttpRequestMessage(HttpMethod.Get, Url) { Headers = { Authorization = new("Bearer", "not.a.token") } }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.invalid_token");
    }

    [Fact]
    public async Task Through_the_gateway_the_menu_is_the_same_and_still_never_stored()
    {
        var visitor = await Visitor.SignInAsync(platform, roleCodes: "system-administrator");
        var direct = await MenuAsync(await visitor.AtIdentityAsync(Url));

        using var response = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, Url);

        var viaGateway = await MenuAsync(response);
        viaGateway.Lines.ShouldBe(direct.Lines);
        viaGateway.Version.ShouldBe(direct.Version);
        response.Headers.GetValues("Cache-Control").Single().ShouldBe("no-store");
    }
}
