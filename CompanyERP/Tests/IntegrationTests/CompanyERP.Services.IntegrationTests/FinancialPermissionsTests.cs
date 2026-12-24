using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.TestSupport;
using Npgsql;
using static CompanyERP.Services.IntegrationTests.Support.FinancialKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What the catalog says about Financial Management once the migrator has written the manifest into the real database, and who holds it: the five actions of the life cycle,
/// the menu with its two pages, and the System Administrator role, which holds every action on every module and so these too, with nothing added to it.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class FinancialPermissionsTests(PlatformFixture platform)
{
    private IServiceProvider Identity => platform.Identity.Services;

    private const string Menu = "administration.basic.financial-management";

    private static async Task<List<string[]>> CatalogAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var rows = new List<string[]>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(index => reader.IsDBNull(index) ? string.Empty : Convert.ToString(reader.GetValue(index), System.Globalization.CultureInfo.InvariantCulture)!)]);
        }

        return rows;
    }

    [Fact]
    public async Task The_five_actions_of_the_life_cycle_are_in_the_catalog_with_their_names_and_the_one_that_covers_them_all_still_comes_last()
    {
        var actions = await CatalogAsync("SELECT code, name FROM identity.permission_actions WHERE NOT is_deleted ORDER BY sort_order");

        actions.Select(row => row[0]).ShouldBe(["view", "create", "edit", "delete", "restore", "approve", "reject", "export", "print", "import", "open", "close", "lock", "reopen", "reopen-locked", "send", "finalise", "all"]);
        actions.Single(row => row[0] == "reopen-locked")[1].ShouldBe("Reopen locked");
        actions.Single(row => row[0] == "reopen")[1].ShouldBe("Reopen");
    }

    [Fact]
    public async Task The_menu_and_its_two_pages_are_in_the_catalog_with_the_icon_and_the_routes_of_the_manifest_after_the_roles()
    {
        var nodes = await CatalogAsync(
            "SELECT node.code, node.type, node.name, coalesce(node.icon, ''), coalesce(node.route, ''), parent.code, node.sort_order FROM identity.permission_nodes node JOIN identity.permission_nodes parent ON parent.id = node.parent_id WHERE node.code LIKE @prefix AND NOT node.is_deleted ORDER BY node.code",
            ("prefix", $"{Menu}%"));

        nodes.ShouldBe(
        [
            [Menu, "Menu", "Financial Management", "calendar-days", "", "administration.basic", "5"],
            [$"{Menu}.financial-period", "Page", "Financial Period", "", "/administration/financial-periods", Menu, "1"],
            [$"{Menu}.financial-year", "Page", "Financial Year", "", "/administration/financial-years", Menu, "0"],
        ]);
    }

    [Fact]
    public async Task Each_page_has_the_ten_permissions_the_usual_ones_without_export_and_print_and_the_five_of_the_life_cycle()
    {
        foreach (var page in new[] { $"{Menu}.financial-year", $"{Menu}.financial-period" })
        {
            var codes = await CatalogAsync("SELECT code FROM identity.permissions WHERE code LIKE @prefix AND is_active AND NOT is_deleted ORDER BY code", ("prefix", $"{page}.%"));

            codes.Select(row => row[0]).Order().ShouldBe(
                new[] { "view", "create", "edit", "delete", "restore", "open", "close", "lock", "reopen", "reopen-locked" }.Select(action => $"{page}.{action}").Order(),
                $"the permissions of {page}");
        }
    }

    [Fact]
    public async Task The_system_administrator_holds_every_new_permission_without_anything_being_added_to_the_role()
    {
        var administrator = await Visitor.SignInAsync(platform, roleCodes: "system-administrator");

        var snapshot = await TestAccounts.SnapshotOfAsync(platform, administrator.User.Id);

        var held = snapshot.GetProperty("permissions").EnumerateArray().Select(code => code.GetString()!).ToHashSet();
        foreach (var code in AllPermissions)
        {
            held.ShouldContain(code);
        }

        held.Count(code => code.StartsWith(Menu, StringComparison.Ordinal)).ShouldBe(20);

        // The role is one grant of every action on the whole module: the new pages are under it, so they are covered.
        (await CatalogAsync(
            "SELECT count(*) FROM identity.role_permissions g JOIN identity.roles r ON r.id = g.role_id JOIN identity.permission_nodes n ON n.id = g.node_id JOIN identity.permission_actions a ON a.id = g.action_id WHERE r.code = 'system-administrator' AND n.code = 'administration' AND a.code = 'all' AND NOT g.is_deleted"))[0][0].ShouldBe("1");
    }

    [Fact]
    public async Task The_system_administrator_works_with_years_and_periods_through_a_real_token_with_nothing_given_beyond_the_company()
    {
        var administrator = await Visitor.SignInAsync(platform, roleCodes: "system-administrator");
        var company = await TestAccounts.CreateCompanyAsync(platform);
        await TestAccounts.GiveAccessAsync(Identity, administrator.User.Id, company);

        // The company was given a moment ago in Identity's database, and the service learns of it within seconds: ask until it does.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        HttpResponseMessage response;
        while (true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Years);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", administrator.AccessToken);
            request.Headers.Add("X-Company-Id", company.ToString(System.Globalization.CultureInfo.InvariantCulture));
            request.Content = JsonContent.Create(YearForm(2026, pattern: "quarterly"));
            response = await platform.Administration.CreateClient().SendAsync(request, Ct);
            if (response.StatusCode != HttpStatusCode.Forbidden || clock.Elapsed > TimeSpan.FromSeconds(20))
            {
                break;
            }

            response.Dispose();
            await Task.Delay(100, Ct);
        }

        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
            var year = await response.ReadJsonAsync();

            using var open = new HttpRequestMessage(HttpMethod.Post, $"{YearUrl(year.Id())}/open");
            open.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", administrator.AccessToken);
            open.Headers.Add("X-Company-Id", company.ToString(System.Globalization.CultureInfo.InvariantCulture));
            using var opened = await platform.Administration.CreateClient().SendAsync(open, Ct);
            opened.StatusCode.ShouldBe(HttpStatusCode.OK, await opened.Content.ReadAsStringAsync(Ct));
        }
    }

    [Fact]
    public async Task The_menu_a_system_administrator_sees_has_financial_management_with_a_page_for_the_years_and_one_for_the_periods()
    {
        var administrator = await Visitor.SignInAsync(platform, roleCodes: "system-administrator");

        using var response = await administrator.AtIdentityAsync("/api/v1/me/navigation");

        var body = await response.ReadJsonAsync();
        var basic = body.GetProperty("modules")[1].GetProperty("items")[0]; // the dashboard is first, then Administration
        var financial = basic.GetProperty("items")[5];
        financial.StringProperty("code").ShouldBe(Menu);
        financial.StringProperty("name").ShouldBe("Financial Management");
        financial.StringProperty("kind").ShouldBe("menu");
        financial.StringProperty("icon").ShouldBe("calendar-days");
        financial.GetProperty("route").ValueKind.ShouldBe(JsonValueKind.Null, "a menu with two pages has no route of its own");
        financial.GetProperty("items").EnumerateArray().Select(item => (item.StringProperty("name"), item.StringProperty("kind"), item.StringProperty("route"))).ShouldBe(
        [
            ("Financial Year", "page", "/administration/financial-years"),
            ("Financial Period", "page", "/administration/financial-periods"),
        ]);
    }

    [Fact]
    public async Task A_role_that_grants_the_right_to_view_one_page_shows_that_page_alone_as_the_menu_and_a_grant_to_open_shows_nothing()
    {
        var viewer = await TestAccounts.CreateRoleAsync(Identity, ($"{Menu}.financial-period", "view"));
        var opener = await TestAccounts.CreateRoleAsync(Identity, ($"{Menu}.financial-year", "open"), ($"{Menu}.financial-year", "reopen-locked"));

        var viewing = await Visitor.SignInAsync(platform, roleCodes: viewer);
        var opening = await Visitor.SignInAsync(platform, roleCodes: opener);

        var shown = (await (await viewing.AtIdentityAsync("/api/v1/me/navigation")).ReadJsonAsync()).GetProperty("modules")[1].GetProperty("items")[0].GetProperty("items").EnumerateArray().ToList();
        shown.Select(item => item.StringProperty("code")).ShouldBe([Menu]);
        shown[0].StringProperty("route").ShouldBe("/administration/financial-periods", "the menu with one page to open is that page");
        shown[0].GetProperty("items").GetArrayLength().ShouldBe(0);

        var none = await (await opening.AtIdentityAsync("/api/v1/me/navigation")).ReadJsonAsync();
        none.GetProperty("modules").EnumerateArray().Select(module => module.StringProperty("code")).ShouldBe(["dashboard", "settings"], "only the right to view a page shows it; the dashboard is everybody's");
    }

    [Fact]
    public async Task A_grant_of_one_action_of_the_life_cycle_gives_that_permission_and_no_other()
    {
        var role = await TestAccounts.CreateRoleAsync(Identity, ($"{Menu}.financial-year", "reopen-locked"), ($"{Menu}.financial-period", "lock"));
        var person = await Visitor.SignInAsync(platform, roleCodes: role);

        var held = (await TestAccounts.SnapshotOfAsync(platform, person.User.Id)).GetProperty("permissions").EnumerateArray().Select(code => code.GetString()!).Where(code => code.StartsWith(Menu, StringComparison.Ordinal));

        held.Order().ShouldBe([$"{Menu}.financial-period.lock", $"{Menu}.financial-year.reopen-locked"]);
    }
}
