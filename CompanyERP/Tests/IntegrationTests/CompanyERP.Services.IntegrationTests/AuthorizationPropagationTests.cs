using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Identity.Domain.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Identity decides, every other service enforces, and a change made in Identity's database must reach the other services within seconds.
/// Each test makes a real change in Identity (the way the administration screens will) and watches a real call to Administration change its answer.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class AuthorizationPropagationTests(PlatformFixture platform)
{
    private const string CompanyView = "/api/v1/test-probe/company-view";
    private const string CompanyCreate = "/api/v1/test-probe/company-create";
    private const string SignedIn = "/api/v1/test-probe/signed-in";
    private const string Anyone = "/api/v1/test-probe/anyone";
    private const string Undeclared = "/api/v1/test-probe/undeclared";

    private const string ViewPage = PermissionCodes.Administration.Basic.Companies.Company.Page;

    /// <summary>"Within seconds" is the promise; the tests poll Identity's change feed every 0.2 s, production every 2 s.</summary>
    private static readonly TimeSpan Promise = TimeSpan.FromSeconds(5);

    private IServiceProvider Identity => platform.Identity.Services;

    /// <summary>A person with a session at Identity and an access token they use against Administration.</summary>
    private sealed class Visitor(AuthClient identity, HttpClient administration, TestUser user)
    {
        public TestUser User => user;

        public AuthClient Identity => identity;

        public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

        public Task<HttpResponseMessage> PostAsync(string path) => SendAsync(HttpMethod.Post, path);

        private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", identity.AccessToken);
            return await administration.SendAsync(request, Ct);
        }
    }

    private async Task<Visitor> SignInAsync(bool mustChangePassword = false, params string[] roles)
    {
        var user = await TestAccounts.CreateUserAsync(Identity, null, mustChangePassword, true, roles);
        var client = new AuthClient(platform.Identity.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false }));
        await client.SignInAsync(user);
        return new Visitor(client, platform.Administration.CreateClient(), user);
    }

    private Task<string> RoleAsync(params (string Node, string Action)[] grants) => TestAccounts.CreateRoleAsync(Identity, grants);

    private static async Task<string?> CodeAsync(HttpResponseMessage response) => (await response.ReadJsonAsync()).StringProperty("code");

    /// <summary>Asks again until the answer is the one expected, and fails if that takes longer than the promise.</summary>
    private static async Task<HttpResponseMessage> UntilAsync(Func<Task<HttpResponseMessage>> call, HttpStatusCode expected, TimeSpan? within = null)
    {
        var clock = Stopwatch.StartNew();
        HttpResponseMessage response;

        while (true)
        {
            response = await call();
            if (response.StatusCode == expected || clock.Elapsed > (within ?? Promise))
            {
                break;
            }

            response.Dispose();
            await Task.Delay(50, Ct);
        }

        response.StatusCode.ShouldBe(expected, $"after waiting {clock.Elapsed.TotalSeconds:0.0} s");
        return response;
    }

    private static long VersionOf(HttpResponseMessage response) =>
        long.Parse(response.Headers.GetValues("X-Authz-Version").Single(), CultureInfo.InvariantCulture);

    // --- what each kind of access rule does -------------------------------------------------------------------------------------

    [Fact]
    public async Task A_signed_in_user_with_no_grant_is_refused_for_permission_and_a_stranger_is_refused_for_identity()
    {
        var visitor = await SignInAsync();

        using (var denied = await visitor.GetAsync(CompanyView))
        {
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(denied)).ShouldBe("auth.permission_denied");
        }

        using (var signedIn = await visitor.GetAsync(SignedIn))
        {
            signedIn.StatusCode.ShouldBe(HttpStatusCode.OK, "an endpoint that asks only for a sign-in asks for nothing more");
        }

        using var stranger = await platform.Administration.CreateClient().GetAsync(CompanyView, Ct);
        stranger.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(stranger)).ShouldBe("auth.unauthenticated");
    }

    [Fact]
    public async Task An_endpoint_declared_public_needs_nothing()
    {
        using var response = await platform.Administration.CreateClient().GetAsync(Anyone, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_endpoint_that_declares_no_access_rule_is_closed_to_everyone_even_the_system_administrator()
    {
        var administrator = await SignInAsync(roles: "system-administrator");

        using (var closed = await administrator.GetAsync(Undeclared))
        {
            closed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(closed)).ShouldBe("auth.permission_denied");
        }

        using var anonymous = await platform.Administration.CreateClient().GetAsync(Undeclared, Ct);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // --- changes made in Identity reach Administration ----------------------------------------------------------------------------

    [Fact]
    public async Task A_role_given_after_sign_in_opens_the_endpoint_within_seconds_and_taking_it_away_closes_it_again()
    {
        var visitor = await SignInAsync();
        (await visitor.GetAsync(CompanyView)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var role = await RoleAsync((ViewPage, "view"));
        await TestAccounts.AssignRoleAsync(Identity, visitor.User.Id, role);

        using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.OK))
        {
        }

        using (var other = await visitor.PostAsync(CompanyCreate))
        {
            other.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "view is not create: each action is granted on its own");
        }

        await TestAccounts.RemoveRoleAsync(Identity, visitor.User.Id, role);

        using var closed = await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.Forbidden);
        (await CodeAsync(closed)).ShouldBe("auth.permission_denied");
    }

    [Fact]
    public async Task A_grant_on_the_whole_module_covers_every_page_beneath_it_and_a_denial_lower_down_makes_an_exception()
    {
        var visitor = await SignInAsync();
        var role = await RoleAsync((PermissionCodes.Administration.Module, ActionCodes.All));
        await TestAccounts.AssignRoleAsync(Identity, visitor.User.Id, role);

        using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.OK))
        {
        }

        using (await UntilAsync(() => visitor.PostAsync(CompanyCreate), HttpStatusCode.OK))
        {
        }

        await TestAccounts.RuleAsync(Identity, visitor.User.Id, ViewPage, "create", PermissionEffect.Deny);

        using (await UntilAsync(() => visitor.PostAsync(CompanyCreate), HttpStatusCode.Forbidden))
        {
        }

        (await visitor.GetAsync(CompanyView)).StatusCode.ShouldBe(HttpStatusCode.OK, "only the one action was denied");
    }

    [Fact]
    public async Task A_direct_denial_beats_a_role_and_lifting_it_gives_the_access_back()
    {
        var visitor = await SignInAsync();
        await TestAccounts.AssignRoleAsync(Identity, visitor.User.Id, await RoleAsync((ViewPage, "view")));
        using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.OK))
        {
        }

        await TestAccounts.RuleAsync(Identity, visitor.User.Id, ViewPage, "view", PermissionEffect.Deny);
        using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.Forbidden))
        {
        }

        await TestAccounts.RemoveRuleAsync(Identity, visitor.User.Id, ViewPage, "view");
        using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.OK))
        {
        }
    }

    [Fact]
    public async Task A_direct_grant_is_enough_on_its_own_and_a_role_that_is_switched_off_stops_counting()
    {
        var granted = await SignInAsync();
        await TestAccounts.RuleAsync(Identity, granted.User.Id, ViewPage, "view", PermissionEffect.Grant);
        using (await UntilAsync(() => granted.GetAsync(CompanyView), HttpStatusCode.OK))
        {
        }

        var viaRole = await SignInAsync();
        var role = await RoleAsync((ViewPage, "view"));
        await TestAccounts.AssignRoleAsync(Identity, viaRole.User.Id, role);
        using (await UntilAsync(() => viaRole.GetAsync(CompanyView), HttpStatusCode.OK))
        {
        }

        await TestAccounts.SetRoleActiveAsync(Identity, role, active: false);
        using (await UntilAsync(() => viaRole.GetAsync(CompanyView), HttpStatusCode.Forbidden))
        {
        }

        await TestAccounts.SetRoleActiveAsync(Identity, role, active: true);
        using (await UntilAsync(() => viaRole.GetAsync(CompanyView), HttpStatusCode.OK))
        {
        }
    }

    [Fact]
    public async Task One_change_to_a_role_reaches_everyone_who_holds_it()
    {
        var role = await RoleAsync((ViewPage, "view"));
        var people = new List<Visitor>();
        for (var index = 0; index < 3; index++)
        {
            var visitor = await SignInAsync();
            await TestAccounts.AssignRoleAsync(Identity, visitor.User.Id, role);
            people.Add(visitor);
        }

        foreach (var visitor in people)
        {
            using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.OK))
            {
            }
        }

        await TestAccounts.SetRoleActiveAsync(Identity, role, active: false);

        foreach (var visitor in people)
        {
            using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.Forbidden))
            {
            }
        }
    }

    [Fact]
    public async Task Switching_an_account_off_stops_the_tokens_it_already_holds_in_every_service()
    {
        var visitor = await SignInAsync(roles: "system-administrator");
        (await visitor.GetAsync(CompanyView)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await TestAccounts.DeactivateUserAsync(Identity, visitor.User.Id);

        using var response = await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.account_inactive");
    }

    [Fact]
    public async Task Signing_out_at_identity_ends_the_token_in_the_other_services_within_seconds()
    {
        var visitor = await SignInAsync(roles: "system-administrator");
        (await visitor.GetAsync(CompanyView)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await visitor.Identity.LogoutAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var response = await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.session_revoked");
    }

    [Fact]
    public async Task A_required_password_change_holds_in_the_other_services_too_until_it_is_done()
    {
        var visitor = await SignInAsync(mustChangePassword: true, "system-administrator");

        using (var blocked = await visitor.GetAsync(CompanyView))
        {
            blocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(blocked)).ShouldBe("auth.password_change_required");
        }

        using (var alsoBlocked = await visitor.GetAsync(SignedIn))
        {
            alsoBlocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "even an endpoint that needs only a sign-in");
        }

        using (var change = await visitor.Identity.PostAsync("/api/v1/auth/change-password", new { currentPassword = visitor.User.Password, newPassword = "chosen-after-the-gate-1" }))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.OK))
        {
        }
    }

    [Fact]
    public async Task Every_response_tells_the_browser_the_version_of_its_permissions_and_the_version_moves_when_they_change()
    {
        var visitor = await SignInAsync();

        long before;
        using (var first = await visitor.GetAsync(SignedIn))
        {
            before = VersionOf(first);
        }

        await TestAccounts.RuleAsync(Identity, visitor.User.Id, ViewPage, "view", PermissionEffect.Grant);
        using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.OK))
        {
        }

        using var after = await visitor.GetAsync(SignedIn);
        VersionOf(after).ShouldBeGreaterThan(before, "a browser that sees a newer version fetches its permissions and menus again");
    }

    // --- Identity cannot be reached ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Without_news_from_Identity_for_too_long_a_service_refuses_rather_than_trust_what_it_remembers_and_recovers_when_Identity_returns()
    {
        var visitor = await SignInAsync(roles: "system-administrator");
        (await visitor.GetAsync(CompanyView)).StatusCode.ShouldBe(HttpStatusCode.OK);

        platform.IdentityOutage.Down = true;
        try
        {
            (await visitor.GetAsync(CompanyView)).StatusCode.ShouldBe(HttpStatusCode.OK, "a short silence changes nothing: what was learned moments ago is still good");

            using var refused = await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.ServiceUnavailable, within: TimeSpan.FromSeconds(20));
            (await CodeAsync(refused)).ShouldBe("auth.authorization_unavailable");
        }
        finally
        {
            platform.IdentityOutage.Down = false;
        }

        using (await UntilAsync(() => visitor.GetAsync(CompanyView), HttpStatusCode.OK, within: TimeSpan.FromSeconds(20)))
        {
        }
    }

    // --- Identity's side of it ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_snapshot_and_the_change_feed_are_never_reachable_from_outside()
    {
        var client = platform.Identity.CreateClient();

        foreach (var path in new[] { "/internal/v1/security/snapshots/1", "/internal/v1/security/changes", "/internal/v1/auth/jwks", "/internal/v1/auth/openid-configuration" })
        {
            using var onThePublicPort = await client.GetAsync(path, Ct);
            onThePublicPort.StatusCode.ShouldBe(HttpStatusCode.NotFound, $"{path} on the public port");

            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add(LocalPortStartupFilter.HeaderName, "7201");
            using var withoutAKey = await client.SendAsync(request, Ct);
            withoutAKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, $"{path} on the internal port without the key");

            using var keyed = new HttpRequestMessage(HttpMethod.Get, path);
            keyed.Headers.Add(LocalPortStartupFilter.HeaderName, "7201");
            keyed.Headers.Add("X-Internal-Api-Key", ServiceFactory<IdentityApi>.InternalKey);
            using var allowed = await client.SendAsync(keyed, Ct);
            allowed.StatusCode.ShouldBe(HttpStatusCode.OK, $"{path} on the internal port with the key");
        }
    }

    [Fact]
    public async Task The_published_keys_are_public_keys_only()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/internal/v1/auth/jwks");
        request.Headers.Add(LocalPortStartupFilter.HeaderName, "7201");
        request.Headers.Add("X-Internal-Api-Key", ServiceFactory<IdentityApi>.InternalKey);

        using var response = await platform.Identity.CreateClient().SendAsync(request, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);

        var keys = (await response.ReadJsonAsync()).GetProperty("keys").EnumerateArray().ToList();
        keys.ShouldNotBeEmpty();
        foreach (var key in keys)
        {
            key.StringProperty("kty").ShouldBe("EC");
            key.StringProperty("crv").ShouldBe("P-256");
            key.StringProperty("alg").ShouldBe("ES256");
            key.StringProperty("use").ShouldBe("sig");
            key.StringProperty("kid").ShouldNotBeNullOrWhiteSpace();
            key.TryGetProperty("d", out _).ShouldBeFalse("the private part must never be published");
        }

        body.ShouldNotContain("PRIVATE KEY");
    }
}
