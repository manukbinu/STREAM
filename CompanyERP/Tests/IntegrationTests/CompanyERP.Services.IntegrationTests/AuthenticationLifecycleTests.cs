using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Time.Testing;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>Identity on its own, on the real database, with a clock the tests move: so a session can be left idle for eight hours in a millisecond.</summary>
public sealed class IdentityWithClock : IDisposable
{
    public IdentityWithClock()
    {
        Clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        Factory = new ServiceFactory<IdentityApi> { Time = Clock };
    }

    public FakeTimeProvider Clock { get; }

    public ServiceFactory<IdentityApi> Factory { get; }

    public void Dispose()
    {
        Factory.Dispose();

        // Events stamped by a clock moved months ahead would wait in the shared outbox for a day that does not come.
        OutboxResidue.ClearFutureDatedAsync().GetAwaiter().GetResult();
    }
}

/// <summary>
/// The whole token life cycle through the real HTTP endpoints: signing in, using an access token, renewing it, ending the session, changing
/// the password; and everything that must go wrong when it should (wrong passwords, lockout, expiry, theft, a cross-site request).
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class AuthenticationLifecycleTests(IdentityWithClock fixture) : IClassFixture<IdentityWithClock>
{
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan SkewAndALittle = TimeSpan.FromSeconds(31);

    private IServiceProvider Identity => fixture.Factory.Services;

    private AuthClient NewClient() => new(fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false }));

    private Task<TestUser> NewUserAsync(bool mustChangePassword = false, bool active = true, params string[] roles) =>
        TestAccounts.CreateUserAsync(Identity, null, mustChangePassword, active, roles);

    private void Advance(TimeSpan by) => fixture.Clock.Advance(by);

    private static async Task<string?> CodeAsync(HttpResponseMessage response) => (await response.ReadJsonAsync()).StringProperty("code");

    // --- signing in -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Signing_in_returns_an_access_token_and_sets_a_protected_refresh_cookie()
    {
        var user = await NewUserAsync();
        var client = NewClient();

        using var response = await client.LoginAsync(user.Username, user.Password);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.ReadJsonAsync();
        body.StringProperty("tokenType").ShouldBe("Bearer");
        body.GetProperty("expiresInSeconds").GetInt32().ShouldBeInRange(595, 600);
        body.GetProperty("user").StringProperty("username").ShouldBe(user.Username);
        body.GetProperty("user").GetProperty("mustChangePassword").GetBoolean().ShouldBeFalse();
        client.AccessToken!.Split('.').Length.ShouldBe(3, "an access token is a JWT");

        var cookie = client.LastSetCookie!.ToLowerInvariant();
        cookie.ShouldContain("httponly");
        cookie.ShouldContain("samesite=strict");
        cookie.ShouldContain("path=/api/v1/auth");
        cookie.ShouldNotContain("expires", Case.Insensitive, "without remember-me it is a session cookie that goes when the browser closes");

        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain(client.RefreshCookie!, Case.Sensitive, "the refresh token is never in a response body");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task Remember_me_makes_the_cookie_outlive_the_browser()
    {
        var user = await NewUserAsync();
        var client = NewClient();

        using var response = await client.LoginAsync(user.Username, user.Password, rememberMe: true);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        client.LastSetCookie!.ToLowerInvariant().ShouldContain("expires=");
    }

    [Fact]
    public async Task The_access_token_holds_the_user_and_the_session_and_nothing_about_permissions()
    {
        var user = await NewUserAsync(roles: "system-administrator");
        var client = NewClient();
        await client.SignInAsync(user);

        var payload = client.AccessToken!.Split('.')[1];
        var json = System.Text.Encoding.UTF8.GetString(Microsoft.IdentityModel.Tokens.Base64UrlEncoder.DecodeBytes(payload));
        using var document = JsonDocument.Parse(json);

        document.RootElement.EnumerateObject().Select(property => property.Name).Order().ShouldBe(["aud", "exp", "iat", "iss", "jti", "nbf", "sid", "sub"]);
        document.RootElement.GetProperty("sub").GetString().ShouldBe(user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_username_or_an_email_works_in_any_case()
    {
        var user = await NewUserAsync();

        foreach (var name in new[] { user.Username, user.Username.ToUpperInvariant(), user.Email, user.Email.ToUpperInvariant() })
        {
            using var response = await NewClient().LoginAsync(name, user.Password);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, name);
        }
    }

    [Fact]
    public async Task Every_way_of_failing_looks_exactly_the_same()
    {
        var real = await NewUserAsync();
        var deactivated = await NewUserAsync(active: false);

        var attempts = new (string Name, string Password)[]
        {
            (real.Username, "the-wrong-password"),
            ("nobody-by-this-name", real.Password),
            (deactivated.Username, deactivated.Password),
            ("system", "anything at all"),
        };

        var answers = new List<(HttpStatusCode Status, string? Code, string? Title, string? Detail)>();
        foreach (var (name, password) in attempts)
        {
            using var response = await NewClient().LoginAsync(name, password);
            var json = await response.ReadJsonAsync();
            answers.Add((response.StatusCode, json.StringProperty("code"), json.StringProperty("title"), json.StringProperty("detail")));
        }

        answers.Distinct().Count().ShouldBe(1, "the answer must not reveal which names exist, which are switched off, or which is the system");
        answers[0].Status.ShouldBe(HttpStatusCode.Unauthorized);
        answers[0].Code.ShouldBe("auth.invalid_credentials");
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_against_the_right_one_until_the_lockout_passes()
    {
        var user = await NewUserAsync();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var wrong = await NewClient().LoginAsync(user.Username, "wrong-password-" + attempt);
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using (var locked = await NewClient().LoginAsync(user.Username, user.Password))
        {
            locked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(locked)).ShouldBe("auth.invalid_credentials", "a lockout is not announced to whoever is guessing");
        }

        Advance(TimeSpan.FromMinutes(14));
        using (var stillLocked = await NewClient().LoginAsync(user.Username, user.Password))
        {
            stillLocked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        Advance(TimeSpan.FromMinutes(1.1));
        using var open = await NewClient().LoginAsync(user.Username, user.Password);
        open.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_success_in_between_keeps_the_count_from_ever_reaching_the_lockout()
    {
        var user = await NewUserAsync();

        for (var round = 0; round < 3; round++)
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                (await NewClient().LoginAsync(user.Username, "wrong")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            }

            (await NewClient().LoginAsync(user.Username, user.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Theory]
    [InlineData("", "password")]
    [InlineData("someone", "")]
    public async Task Empty_fields_are_a_validation_error_with_the_field_named(string name, string password)
    {
        using var response = await NewClient().LoginAsync(name, password);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.ReadJsonAsync()).GetProperty("errors").EnumerateObject().ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_sign_in_that_does_not_come_from_the_application_is_refused()
    {
        var user = await NewUserAsync();

        var withoutHeader = NewClient();
        withoutHeader.SendClientHeader = false;
        using (var response = await withoutHeader.LoginAsync(user.Username, user.Password))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(response)).ShouldBe("auth.client_header_missing");
        }

        var fromAnotherSite = NewClient();
        fromAnotherSite.Origin = "https://evil.example";
        using (var response = await fromAnotherSite.LoginAsync(user.Username, user.Password))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(response)).ShouldBe("auth.origin_not_allowed");
        }
    }

    // --- using the access token -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_access_token_opens_what_needs_a_sign_in_and_every_response_carries_the_permissions_version()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);

        using var response = await client.GetAsync("/api/v1/me");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.ReadJsonAsync()).StringProperty("username").ShouldBe(user.Username);
        response.Headers.GetValues("X-Authz-Version").Single().ShouldMatch("^[0-9]+$");
    }

    [Fact]
    public async Task Without_a_token_or_with_a_bad_one_the_answer_says_which()
    {
        var client = NewClient();

        using (var none = await client.GetAsync("/api/v1/me", bearer: null))
        {
            none.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(none)).ShouldBe("auth.unauthenticated");
            none.Headers.WwwAuthenticate.ToString().ShouldBe("Bearer");
        }

        using (var garbage = await client.GetAsync("/api/v1/me", bearer: "not.a.token"))
        {
            garbage.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(garbage)).ShouldBe("auth.invalid_token");
        }
    }

    [Fact]
    public async Task A_tampered_token_is_refused()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);

        var parts = client.AccessToken!.Split('.');
        var forged = $"{parts[0]}.{Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode("{\"sub\":\"1\",\"sid\":\"1\"}")}.{parts[2]}";

        using var response = await client.GetAsync("/api/v1/me", bearer: forged);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.invalid_token");
    }

    [Fact]
    public async Task An_expired_token_says_so_and_the_refresh_cookie_gets_a_new_one()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);
        var first = client.AccessToken!;

        Advance(AccessTokenLifetime + SkewAndALittle);

        using (var expired = await client.GetAsync("/api/v1/me"))
        {
            expired.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(expired)).ShouldBe("auth.token_expired");
        }

        using (var renewed = await client.RefreshAsync())
        {
            renewed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        client.AccessToken.ShouldNotBe(first);
        (await client.GetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_token_of_an_account_that_has_since_been_switched_off_is_refused_at_once()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);
        (await client.GetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK);

        await TestAccounts.DeactivateUserAsync(Identity, user.Id);

        using var response = await client.GetAsync("/api/v1/me");
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.account_inactive");
    }

    // --- renewing ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Renewing_replaces_the_refresh_cookie_and_the_old_one_stops_working()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);
        var first = client.RefreshCookie!;

        using (var renewed = await client.RefreshAsync())
        {
            renewed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        client.RefreshCookie.ShouldNotBe(first, "every use of a refresh token issues a new one");

        Advance(TimeSpan.FromSeconds(11));
        client.RefreshCookie = first;
        using var replay = await client.RefreshAsync();
        replay.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_duplicate_request_just_after_the_first_is_answered_without_a_second_cookie()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);
        var used = client.RefreshCookie!;

        using var first = await client.RefreshAsync();
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        var theCookieThatCounts = client.RefreshCookie;

        client.RefreshCookie = used; // the same browser's second tab, a moment later
        using var duplicate = await client.RefreshAsync();

        duplicate.StatusCode.ShouldBe(HttpStatusCode.OK);
        duplicate.Headers.Contains("Set-Cookie").ShouldBeFalse("the first response's cookie is the right one; this one must not replace it");
        client.RefreshCookie.ShouldBe(used, "the client was not given a new cookie, so it still holds what it sent");

        client.RefreshCookie = theCookieThatCounts;
        (await client.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Tabs_renewing_at_the_very_same_instant_get_one_new_cookie_between_them_and_nobody_is_signed_out()
    {
        for (var round = 0; round < 5; round++)
        {
            var user = await NewUserAsync();
            var first = NewClient();
            await first.SignInAsync(user);
            var shared = first.RefreshCookie!;

            // Eight tabs holding the same cookie all ask at once.
            var tabs = Enumerable.Range(0, 8).Select(_ =>
            {
                var tab = NewClient();
                tab.RefreshCookie = shared;
                return tab;
            }).ToList();

            var responses = await Task.WhenAll(tabs.Select(tab => tab.RefreshAsync()));
            try
            {
                responses.Select(response => response.StatusCode).ShouldAllBe(status => status == HttpStatusCode.OK, $"round {round}: nobody is signed out by a race");
                responses.Count(response => response.Headers.Contains("Set-Cookie")).ShouldBe(1, $"round {round}: exactly one tab is given the next cookie");
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }

            // The session is whole: the one cookie that was issued is the live one.
            var winner = tabs.Single(tab => tab.RefreshCookie != shared);
            (await winner.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Presenting_a_used_refresh_token_long_after_is_theft_and_ends_the_whole_session()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);
        var stolen = client.RefreshCookie!;
        var theFirstAccessToken = client.AccessToken!;

        (await client.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK);
        var legitimate = client.RefreshCookie!;

        Advance(TimeSpan.FromSeconds(11)); // past the allowance for a duplicate request
        client.RefreshCookie = stolen;
        using (var theft = await client.RefreshAsync())
        {
            theft.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(theft)).ShouldBe("auth.token_reuse_detected");
        }

        // Nothing from that session works any more, not even the newest token or the access tokens already issued.
        client.RefreshCookie = legitimate;
        using (var afterwards = await client.RefreshAsync())
        {
            afterwards.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(afterwards)).ShouldBe("auth.session_ended");
        }

        using var oldAccess = await client.GetAsync("/api/v1/me", bearer: theFirstAccessToken);
        oldAccess.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(oldAccess)).ShouldBe("auth.session_revoked");
    }

    [Fact]
    public async Task Renewing_without_a_cookie_or_with_a_bad_one_is_refused_and_a_bad_cookie_is_cleared()
    {
        var client = NewClient();

        using (var none = await client.RefreshAsync())
        {
            none.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(none)).ShouldBe("auth.refresh_token_missing");
        }

        client.RefreshCookie = "this-is-not-a-token-this-is-not-a-token-12";
        using var bad = await client.RefreshAsync();
        bad.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(bad)).ShouldBe("auth.refresh_token_invalid");
        client.RefreshCookie.ShouldBeNull("the browser is told to stop sending a token that is no good");
    }

    [Fact]
    public async Task Renewing_needs_the_application_header_too()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);

        client.SendClientHeader = false;
        using var response = await client.RefreshAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // --- how long a session lasts ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_session_left_idle_for_eight_hours_ends()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);

        Advance(TimeSpan.FromHours(8) + TimeSpan.FromSeconds(1));

        using var response = await client.RefreshAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(response)).ShouldBe("auth.session_ended");
    }

    [Fact]
    public async Task Activity_keeps_a_session_alive_but_not_past_twenty_four_hours()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);

        // Busy: renewed every seven hours, so never idle for eight, for the first day.
        for (var hour = 7; hour <= 21; hour += 7)
        {
            Advance(TimeSpan.FromHours(7));
            (await client.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK, $"hour {hour}");
        }

        Advance(TimeSpan.FromHours(3.5)); // 24.5 hours in: busy, but the day is over
        using var response = await client.RefreshAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_remembered_session_slides_for_thirty_days_and_ends_after_ninety()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user, rememberMe: true);

        for (var day = 29; day <= 87; day += 29)
        {
            Advance(TimeSpan.FromDays(29));
            (await client.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK, $"day {day}");
        }

        Advance(TimeSpan.FromDays(4)); // day 91
        (await client.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // --- signing out ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Signing_out_ends_the_session_everywhere_and_clears_the_cookie()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);
        var cookie = client.RefreshCookie!;

        using (var response = await client.LogoutAsync())
        {
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        client.RefreshCookie.ShouldBeNull();

        using (var oldAccess = await client.GetAsync("/api/v1/me"))
        {
            oldAccess.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(oldAccess)).ShouldBe("auth.session_revoked");
        }

        client.RefreshCookie = cookie;
        (await client.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Signing_out_works_when_the_access_token_has_already_expired_and_when_repeated_or_without_a_cookie()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);
        var cookie = client.RefreshCookie!;

        Advance(AccessTokenLifetime + SkewAndALittle);
        (await client.LogoutAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        client.RefreshCookie = cookie;
        (await client.LogoutAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        client.RefreshCookie = null;
        (await client.LogoutAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Signing_out_of_one_session_leaves_the_persons_other_sessions_alone()
    {
        var user = await NewUserAsync();
        var laptop = NewClient();
        var phone = NewClient();
        await laptop.SignInAsync(user);
        await phone.SignInAsync(user);

        (await laptop.LogoutAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await phone.GetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await phone.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // --- changing the password -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Changing_the_password_replaces_it_and_signs_out_every_other_session()
    {
        var user = await NewUserAsync();
        var current = NewClient();
        var elsewhere = NewClient();
        await current.SignInAsync(user);
        await elsewhere.SignInAsync(user);

        using (var change = await current.PostAsync("/api/v1/auth/change-password", new { currentPassword = user.Password, newPassword = "a-brand-new-passphrase" }))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await NewClient().LoginAsync(user.Username, user.Password)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await NewClient().LoginAsync(user.Username, "a-brand-new-passphrase")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await current.GetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var other = await elsewhere.GetAsync("/api/v1/me");
        other.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(other)).ShouldBe("auth.session_revoked");
    }

    [Fact]
    public async Task A_new_password_that_breaks_the_policy_is_explained_field_by_field()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);

        foreach (var (attempt, expectedFragment) in new[] { ("short", "10"), (user.Username, "username"), (user.Password, "not been using") })
        {
            using var response = await client.PostAsync("/api/v1/auth/change-password", new { currentPassword = user.Password, newPassword = attempt });

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, attempt);
            var messages = (await response.ReadJsonAsync()).GetProperty("errors").GetProperty("newPassword").EnumerateArray().Select(m => m.GetString()).ToList();
            messages.ShouldContain(message => message!.Contains(expectedFragment, StringComparison.OrdinalIgnoreCase), attempt);
        }
    }

    [Fact]
    public async Task A_wrong_current_password_is_refused_and_counts_toward_the_lockout()
    {
        var user = await NewUserAsync();
        var client = NewClient();
        await client.SignInAsync(user);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.PostAsync("/api/v1/auth/change-password", new { currentPassword = "not-my-password", newPassword = "a-brand-new-passphrase" });
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await response.ReadJsonAsync()).GetProperty("errors").TryGetProperty("currentPassword", out _).ShouldBeTrue();
        }

        // Guessing the current password with a stolen token is no cheaper than guessing it at the sign-in page: the account is now locked.
        (await NewClient().LoginAsync(user.Username, user.Password)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_person_who_must_change_their_password_can_do_nothing_else_until_they_have()
    {
        var user = await NewUserAsync(mustChangePassword: true, roles: "system-administrator");
        var client = NewClient();

        using (var login = await client.LoginAsync(user.Username, user.Password))
        {
            login.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await login.ReadJsonAsync()).GetProperty("user").GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        }

        (await client.GetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using (var blocked = await client.GetAsync("/api/v1/me/permissions"))
        {
            blocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(blocked)).ShouldBe("auth.password_change_required");
        }

        using (var change = await client.PostAsync("/api/v1/auth/change-password", new { currentPassword = user.Password, newPassword = "chosen-by-the-person-1" }))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await (await client.GetAsync("/api/v1/me")).ReadJsonAsync()).GetProperty("mustChangePassword").GetBoolean().ShouldBeFalse();
    }

    // --- what is allowed ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_system_administrator_holds_every_permission_and_an_ordinary_user_none()
    {
        var administrator = await NewUserAsync(roles: "system-administrator");
        var ordinary = await NewUserAsync();

        var adminClient = NewClient();
        await adminClient.SignInAsync(administrator);
        var ordinaryClient = NewClient();
        await ordinaryClient.SignInAsync(ordinary);

        var adminPermissions = (await (await adminClient.GetAsync("/api/v1/me/permissions")).ReadJsonAsync()).GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ToList();
        var ordinaryPermissions = (await (await ordinaryClient.GetAsync("/api/v1/me/permissions")).ReadJsonAsync()).GetProperty("permissions").EnumerateArray().ToList();

        adminPermissions.ShouldContain("administration.basic.companies.company.view");
        adminPermissions.ShouldContain("administration.basic.users.access.edit");
        adminPermissions.ShouldContain("settings.login-page.login-page.edit");
        adminPermissions.Count.ShouldBeGreaterThan(40);
        ordinaryPermissions.ShouldBeEmpty("an account holds nothing it has not been given");
    }
}
