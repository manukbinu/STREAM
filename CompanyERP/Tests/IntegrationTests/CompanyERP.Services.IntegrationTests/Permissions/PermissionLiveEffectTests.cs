using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using static CompanyERP.Services.IntegrationTests.Permissions.PermissionsTestKit;

namespace CompanyERP.Services.IntegrationTests.Permissions;

/// <summary>
/// A permission changed in one session takes effect in another without signing in again. An administrator changes what a role grants, gives or refuses a person a permission,
/// or gives or takes a role, through the new endpoints; somebody else, signed in all the while, sees the new version of their permissions, the new menu, and the new answer of
/// an endpoint of another service, within seconds. (The tests poll Identity's change feed every 0.2 s; the real services every 2 s.)
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class PermissionLiveEffectTests(PlatformFixture platform)
{
    private const string CompanyViewProbe = "/api/v1/test-probe/company-view";
    private const string CompanyCreateProbe = "/api/v1/test-probe/company-create";
    private const string SignedInProbe = "/api/v1/test-probe/signed-in";
    private const string CompanyMenu = PermissionCodes.Administration.Basic.Companies.Menu;
    private const string BranchMenu = PermissionCodes.Administration.Basic.Branches.Menu;

    private static readonly TimeSpan Promise = TimeSpan.FromSeconds(5);

    private IServiceProvider Identity => platform.Identity.Services;

    /// <summary>Asks again until the answer is the one expected, and fails if that takes longer than the promise.</summary>
    private static async Task<HttpResponseMessage> UntilAsync(Func<Task<HttpResponseMessage>> call, HttpStatusCode expected)
    {
        var clock = Stopwatch.StartNew();
        HttpResponseMessage response;

        while (true)
        {
            response = await call();
            if (response.StatusCode == expected || clock.Elapsed > Promise)
            {
                break;
            }

            response.Dispose();
            await Task.Delay(50, Ct);
        }

        response.StatusCode.ShouldBe(expected, $"after waiting {clock.Elapsed.TotalSeconds:0.0} s");
        return response;
    }

    private static Task<HttpResponseMessage> AdministrationAsync(Visitor visitor, string path, HttpMethod? method = null) =>
        visitor.AtAdministrationAsync(method ?? HttpMethod.Get, path);

    private static long AuthzVersionOf(HttpResponseMessage response) =>
        long.Parse(response.Headers.GetValues("X-Authz-Version").Single(), CultureInfo.InvariantCulture);

    /// <summary>The version of the person's permissions as another service reports it with a response.</summary>
    private static async Task<long> ServiceVersionAsync(Visitor visitor)
    {
        using var response = await AdministrationAsync(visitor, SignedInProbe);
        return AuthzVersionOf(response);
    }

    /// <summary>The codes of every item of the person's menu, at every depth.</summary>
    private static async Task<HashSet<string>> MenuAsync(Visitor visitor)
    {
        using var response = await visitor.IdentityGetAsync("/api/v1/me/navigation");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var codes = new HashSet<string>();
        void Walk(JsonElement items)
        {
            foreach (var item in items.EnumerateArray())
            {
                codes.Add(item.StringProperty("code")!);
                Walk(item.GetProperty("items"));
            }
        }

        Walk((await response.ReadJsonAsync()).GetProperty("modules"));
        return codes;
    }

    /// <summary>Asks until the person's menu has (or has not) the item, or the promise runs out.</summary>
    private static async Task MenuHasAsync(Visitor visitor, string code, bool expected)
    {
        var clock = Stopwatch.StartNew();
        while ((await MenuAsync(visitor)).Contains(code) != expected && clock.Elapsed <= Promise)
        {
            await Task.Delay(50, Ct);
        }

        (await MenuAsync(visitor)).Contains(code).ShouldBe(expected, $"{code} in the menu, after waiting {clock.Elapsed.TotalSeconds:0.0} s");
    }

    // --- a role's permissions ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_an_administrator_grants_a_role_reaches_its_holders_in_the_other_service_and_in_their_menu_without_signing_in_again_and_taking_it_away_closes_it_again()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        var holder = await Visitor.SignInAsync(platform, roleCodes: role.StringProperty("code")!);

        using (var closed = await AdministrationAsync(holder, CompanyViewProbe))
        {
            closed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await MenuAsync(holder)).ShouldNotContain(CompanyMenu);
        var before = await ServiceVersionAsync(holder);

        var granted = await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"));

        using (await UntilAsync(() => AdministrationAsync(holder, CompanyViewProbe), HttpStatusCode.OK))
        {
        }

        await MenuHasAsync(holder, CompanyMenu, expected: true);
        (await ServiceVersionAsync(holder)).ShouldBeGreaterThan(before, "a browser that sees a newer version fetches its permissions and menus again");
        (await HeldByAsync(holder)).ShouldBe([PermissionCodes.Administration.Basic.Companies.Company.View]);

        using (var notCreate = await AdministrationAsync(holder, CompanyCreateProbe, HttpMethod.Post))
        {
            notCreate.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a hidden action called directly is refused: view is not create");
        }

        var more = await SaveRoleAsync(admin, id, VersionOf(granted), Grant(CompanyPage, "view"), Grant(CompanyPage, "create"));
        using (await UntilAsync(() => AdministrationAsync(holder, CompanyCreateProbe, HttpMethod.Post), HttpStatusCode.OK))
        {
        }

        await SaveRoleAsync(admin, id, VersionOf(more));

        using (var closedAgain = await UntilAsync(() => AdministrationAsync(holder, CompanyViewProbe), HttpStatusCode.Forbidden))
        {
            (await CodeAsync(closedAgain)).ShouldBe("auth.permission_denied");
        }

        await MenuHasAsync(holder, CompanyMenu, expected: false);
    }

    [Fact]
    public async Task One_change_to_a_role_reaches_everyone_who_holds_it()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var people = new List<Visitor>();
        for (var index = 0; index < 3; index++)
        {
            people.Add(await Visitor.SignInAsync(platform, roleCodes: role.StringProperty("code")!));
        }

        await SaveRoleAsync(admin, UsersTestKit.IdOf(role), UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"));

        foreach (var person in people)
        {
            using (await UntilAsync(() => AdministrationAsync(person, CompanyViewProbe), HttpStatusCode.OK))
            {
            }
        }
    }

    [Fact]
    public async Task A_hidden_action_called_directly_is_a_403_while_the_visible_one_works_at_identity_itself()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var holder = await Visitor.SignInAsync(platform, roleCodes: role.StringProperty("code")!);
        using (var before = await holder.IdentityGetAsync(Roles))
        {
            before.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await SaveRoleAsync(admin, UsersTestKit.IdOf(role), UsersTestKit.VersionOf(role), Grant(RolePage, "view"));

        using (var list = await holder.IdentityGetAsync(Roles))
        {
            list.StatusCode.ShouldBe(HttpStatusCode.OK, "Identity builds the snapshot of each request itself, so it is at once");
        }

        using var create = await holder.IdentityPostAsync(Roles, new { code = "not-allowed-for-them", name = "Nope" });
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CodeAsync(create)).ShouldBe("auth.permission_denied");
        (await TestAccounts.ReadAsync(Identity, db => db.Roles.AnyAsync(candidate => candidate.Code == "not-allowed-for-them", Ct))).ShouldBeFalse();
    }

    // --- a person's own rules ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_denial_given_to_a_person_closes_what_their_role_opens_and_lifting_it_opens_it_again_while_they_stay_signed_in()
    {
        var admin = await AdministratorAsync(platform);
        var role = await TestAccounts.CreateRoleAsync(Identity, (CompanyPage, "view"));
        var created = await TestAccounts.CreateUserAsync(Identity, roleCodes: role);
        var person = await Visitor.SignInAsync(platform, created);
        using (await UntilAsync(() => AdministrationAsync(person, CompanyViewProbe), HttpStatusCode.OK))
        {
        }

        await MenuHasAsync(person, CompanyMenu, expected: true);
        var before = await ServiceVersionAsync(person);

        var denied = await SaveRuleAsync(admin, created.Id, CompanyPage, "view", "deny", "restricted while the audit runs");

        using (await UntilAsync(() => AdministrationAsync(person, CompanyViewProbe), HttpStatusCode.Forbidden))
        {
        }

        await MenuHasAsync(person, CompanyMenu, expected: false);
        (await ServiceVersionAsync(person)).ShouldBeGreaterThan(before);

        using (var lifted = await admin.IdentityDeleteAsync(UserRules(created.Id, $"/{Id(RuleIdOf(denied, CompanyPage, "view"))}")))
        {
            lifted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using (await UntilAsync(() => AdministrationAsync(person, CompanyViewProbe), HttpStatusCode.OK))
        {
        }

        await MenuHasAsync(person, CompanyMenu, expected: true);
    }

    [Fact]
    public async Task A_direct_grant_given_to_a_person_with_no_role_opens_the_endpoint_and_the_menu_and_lifting_it_closes_them()
    {
        var admin = await AdministratorAsync(platform);
        var created = await TestAccounts.CreateUserAsync(Identity);
        var person = await Visitor.SignInAsync(platform, created);
        using (var closed = await AdministrationAsync(person, CompanyViewProbe))
        {
            closed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        var before = await ServiceVersionAsync(person);
        var granted = await SaveRuleAsync(admin, created.Id, BranchPage, "view", "grant", "covers for a colleague");
        var companyGranted = await SaveRuleAsync(admin, created.Id, CompanyPage, "view", "grant");

        using (await UntilAsync(() => AdministrationAsync(person, CompanyViewProbe), HttpStatusCode.OK))
        {
        }

        await MenuHasAsync(person, BranchMenu, expected: true);
        await MenuHasAsync(person, CompanyMenu, expected: true);
        (await ServiceVersionAsync(person)).ShouldBeGreaterThan(before);

        (await admin.IdentityDeleteAsync(UserRules(created.Id, $"/{Id(RuleIdOf(companyGranted, CompanyPage, "view"))}"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        using (await UntilAsync(() => AdministrationAsync(person, CompanyViewProbe), HttpStatusCode.Forbidden))
        {
        }

        await MenuHasAsync(person, CompanyMenu, expected: false);
        (await MenuAsync(person)).ShouldContain(BranchMenu, "the other rule is still there");
        RulesOf(granted).ShouldBe([$"{BranchPage}|view|grant"]);
    }

    // --- a person's roles --------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_role_given_from_the_roles_side_opens_what_it_grants_for_the_person_who_is_signed_in_and_taking_it_away_closes_it()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        var id = UsersTestKit.IdOf(role);
        await SaveRoleAsync(admin, id, UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"));
        var created = await TestAccounts.CreateUserAsync(Identity);
        var person = await Visitor.SignInAsync(platform, created);
        using (var closed = await AdministrationAsync(person, CompanyViewProbe))
        {
            closed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        var before = await ServiceVersionAsync(person);

        (await admin.IdentityPostAsync(RoleUsers(id), new { userId = created.Id })).StatusCode.ShouldBe(HttpStatusCode.OK);

        using (await UntilAsync(() => AdministrationAsync(person, CompanyViewProbe), HttpStatusCode.OK))
        {
        }

        await MenuHasAsync(person, CompanyMenu, expected: true);
        (await ServiceVersionAsync(person)).ShouldBeGreaterThan(before);

        (await admin.IdentityDeleteAsync(RoleUsers(id, $"/{Id(created.Id)}"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using (await UntilAsync(() => AdministrationAsync(person, CompanyViewProbe), HttpStatusCode.Forbidden))
        {
        }

        await MenuHasAsync(person, CompanyMenu, expected: false);
    }

    [Fact]
    public async Task Giving_the_person_a_role_from_their_own_side_the_access_page_is_seen_the_same_way_by_the_person_the_two_ways_are_one_mechanism()
    {
        var admin = await AdministratorAsync(platform);
        var role = await CreateRoleAsync(admin);
        await SaveRoleAsync(admin, UsersTestKit.IdOf(role), UsersTestKit.VersionOf(role), Grant(CompanyPage, "view"));
        var created = await TestAccounts.CreateUserAsync(Identity);
        var person = await Visitor.SignInAsync(platform, created);

        using var form = await admin.IdentityGetAsync(UsersTestKit.Url(created.Id, "access"));
        var version = (await form.ReadJsonAsync()).GetProperty("version").GetInt64();
        using var saved = await admin.IdentityPutAsync(UsersTestKit.Url(created.Id, "access"), new { version, roleIds = new[] { UsersTestKit.IdOf(role) }, companies = Array.Empty<object>() });
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);

        using (await UntilAsync(() => AdministrationAsync(person, CompanyViewProbe), HttpStatusCode.OK))
        {
        }

        await MenuHasAsync(person, CompanyMenu, expected: true);
    }
}
