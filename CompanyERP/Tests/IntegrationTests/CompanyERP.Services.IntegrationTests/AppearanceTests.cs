using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>GET /api/v1/settings/appearance</c> and what it makes of the three layers: the application's own defaults, the organization's defaults and locks, and what a person chose. Through real
/// HTTP, real tokens and the real database. The organization's policy is one for the whole test database, so every test here uses settings of its own, says nothing about the others,
/// and takes what it set away again.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class AppearanceTests(PlatformFixture platform)
{
    private const string Url = SettingsKit.AppearanceUrl;

    /// <summary>What applies to a setting nobody has said anything about, written out from the contract and not read from the code under test.</summary>
    private static readonly Dictionary<string, string> SystemDefaults = new(StringComparer.Ordinal)
    {
        ["appearance.mode"] = "system",
        ["appearance.density"] = "comfortable",
        ["appearance.effects"] = "full",
        ["appearance.depth"] = "default",
        ["typography.family"] = "system",
        ["typography.scale"] = "default",
        ["typography.weight"] = "regular",
        ["navbar.style"] = "glass",
        ["navbar.height"] = "default",
        ["navbar.position"] = "fixed",
        ["sidebar.state"] = "expanded",
        ["sidebar.position"] = "start",
        ["sidebar.style"] = "glass",
        ["layout.contentWidth"] = "default",
        ["layout.radius"] = "default",
        ["layout.cardStyle"] = "raised",
        ["layout.buttonStyle"] = "raised",
        ["layout.tableStyle"] = "plain",
        ["layout.iconSize"] = "default",
        ["layout.fieldStyle"] = "inset",
    };

    private static readonly string[] ColourKeys = ["appearance.primary", "appearance.secondary", "appearance.accent", "appearance.background", "appearance.text"];

    private static async Task<JsonElement> ReadAsync(AdminPerson person)
    {
        using var response = await person.GetAsync(Url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> SaveOwnAsync(AdminPerson person, string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var response = await person.PutAsync(SettingsKit.PreferencesUrl, body);
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>
    /// What the effective values must be, worked out by hand from the three layers an answer itself carries (so it holds whatever else is in the shared policy): the organization's value if the
    /// setting is locked, else the person's own, else the organization's default, else what applies when nobody has said anything.
    /// </summary>
    private static Dictionary<string, string> Expected(JsonElement body)
    {
        var defaults = SettingsKit.Map(body.GetProperty("defaults"));
        var own = SettingsKit.Map(body.GetProperty("own"));
        var locked = body.GetProperty("locked").EnumerateArray().Select(key => key.GetString()!).ToHashSet(StringComparer.Ordinal);

        var expected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in SystemDefaults.Keys.Concat(ColourKeys))
        {
            string? value = locked.Contains(key)
                ? defaults.GetValueOrDefault(key) ?? SystemDefaults.GetValueOrDefault(key)
                : own.GetValueOrDefault(key) ?? defaults.GetValueOrDefault(key) ?? SystemDefaults.GetValueOrDefault(key);

            if (value is not null)
            {
                expected[key] = value;
            }
        }

        return expected;
    }

    private static void ShouldBeConsistent(JsonElement body)
    {
        body.PropertyNames().ShouldBe(["values", "defaults", "locked", "own"]);
        SettingsKit.Map(body.GetProperty("values")).ShouldBe(Expected(body), ignoreOrder: true);
    }

    // ---- who may ask --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Without_signing_in_it_is_a_401_the_application_can_recognise()
    {
        using var client = platform.Administration.CreateClient();

        using var response = await client.GetAsync(Url, Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task While_a_password_change_is_still_required_it_is_refused()
    {
        var person = (await SettingsKit.EveryoneAsync(platform)).MustChangePassword();

        using var response = await person.GetAsync(Url);

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.password_change_required");
    }

    [Fact]
    public async Task Any_signed_in_person_may_read_how_the_interface_looks_to_them_with_no_permission_at_all_and_it_is_never_cached()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = await person.GetAsync(Url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Cache-Control").Single().ShouldBe("no-store", "how it looks to a person is theirs: never kept by a cache");
    }

    [Fact]
    public async Task It_is_about_the_person_not_a_company_so_a_company_that_is_gone_does_not_stop_it()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = await person.SendAsync(HttpMethod.Get, Url, company: 987654321);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, "the working-context headers are not looked at: a tab holding a company that has since gone can still show its person's appearance");
    }

    // ---- the layers ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_who_has_chosen_nothing_gets_the_applications_defaults_and_no_colour_unless_the_organization_gave_one()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        var body = await ReadAsync(person);

        ShouldBeConsistent(body);
        body.GetProperty("own").EnumerateObject().ShouldBeEmpty();
        body.GetProperty("values").EnumerateObject().Count(property => !ColourKeys.Contains(property.Name)).ShouldBe(20, "every choice has a value; a colour has one only when somebody says one");
    }

    [Fact]
    public async Task What_a_person_saves_is_what_they_get_and_it_comes_back_as_their_own()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        await SaveOwnAsync(person, SettingsKit.Choices(("layout.cardStyle", "flat"), ("appearance.accent", "#ABCDEF"), ("typography.family", "inter")));

        var body = await ReadAsync(person);

        ShouldBeConsistent(body);
        SettingsKit.Map(body.GetProperty("own")).ShouldBe(new Dictionary<string, string> { ["appearance.accent"] = "#abcdef", ["layout.cardStyle"] = "flat", ["typography.family"] = "inter" }, ignoreOrder: true);
        var values = SettingsKit.Map(body.GetProperty("values"));
        (values["layout.cardStyle"], values["appearance.accent"], values["typography.family"]).ShouldBe(("flat", "#abcdef", "inter"));
    }

    [Fact]
    public async Task The_organizations_default_is_what_a_person_gets_until_they_choose_and_their_own_choice_wins_over_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["navbar.height"];

        try
        {
            (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("navbar.height", "tall", false)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            var before = await ReadAsync(person);
            ShouldBeConsistent(before);
            SettingsKit.Map(before.GetProperty("values"))["navbar.height"].ShouldBe("tall");
            SettingsKit.Map(before.GetProperty("defaults"))["navbar.height"].ShouldBe("tall");
            before.GetProperty("locked").EnumerateArray().Select(key => key.GetString()).ShouldNotContain("navbar.height");

            await SaveOwnAsync(person, SettingsKit.Choices(("navbar.height", "compact")));
            var after = await ReadAsync(person);

            ShouldBeConsistent(after);
            SettingsKit.Map(after.GetProperty("values"))["navbar.height"].ShouldBe("compact");
            SettingsKit.Map(after.GetProperty("defaults"))["navbar.height"].ShouldBe("tall", "what the organization says is still told, so the screen can offer to go back to it");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task A_locked_setting_is_the_organizations_whatever_the_person_chose_before_and_it_comes_back_when_the_lock_is_lifted()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["layout.tableStyle"];

        try
        {
            await SaveOwnAsync(person, SettingsKit.Choices(("layout.tableStyle", "striped"), ("layout.iconSize", "large")));

            (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("layout.tableStyle", "plain", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);
            var locked = await ReadAsync(person);

            ShouldBeConsistent(locked);
            locked.GetProperty("locked").EnumerateArray().Select(key => key.GetString()).ShouldContain("layout.tableStyle");
            var values = SettingsKit.Map(locked.GetProperty("values"));
            values["layout.tableStyle"].ShouldBe("plain", "the organization's value, whatever the person chose");
            values["layout.iconSize"].ShouldBe("large", "what is not locked is still theirs");
            SettingsKit.Map(locked.GetProperty("own"))["layout.tableStyle"].ShouldBe("striped", "what they chose is not deleted when a lock comes: it is just not used");

            (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults())).StatusCode.ShouldBe(HttpStatusCode.OK);
            var unlocked = await ReadAsync(person);

            SettingsKit.Map(unlocked.GetProperty("values"))["layout.tableStyle"].ShouldBe("striped", "the lock is lifted and their own choice is theirs again");
            unlocked.GetProperty("locked").EnumerateArray().Select(key => key.GetString()).ShouldNotContain("layout.tableStyle");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task A_locked_setting_with_no_value_is_the_applications_default_and_a_locked_colour_with_no_value_is_no_colour()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["sidebar.position", "appearance.secondary"];

        try
        {
            await SaveOwnAsync(person, SettingsKit.Choices(("sidebar.position", "end"), ("appearance.secondary", "#112233")));
            (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("sidebar.position", null, true), ("appearance.secondary", null, true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            var body = await ReadAsync(person);

            ShouldBeConsistent(body);
            var values = SettingsKit.Map(body.GetProperty("values"));
            values["sidebar.position"].ShouldBe("start", "locked to the application's own default");
            values.ContainsKey("appearance.secondary").ShouldBeFalse("locked to no colour: the built-in colour shows, whatever the person chose");
            SettingsKit.Map(body.GetProperty("defaults")).ContainsKey("sidebar.position").ShouldBeFalse("the organization gave no value");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task The_organization_can_give_a_colour_and_lock_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["appearance.background"];

        try
        {
            (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("appearance.background", "#F5F5F5", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            var body = await ReadAsync(person);

            ShouldBeConsistent(body);
            SettingsKit.Map(body.GetProperty("values"))["appearance.background"].ShouldBe("#f5f5f5");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    // ---- the second browser ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_second_sign_in_of_the_same_person_on_another_device_sees_exactly_what_the_first_saved_and_the_locks_that_apply()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var first = await Visitor.SignInAsync(platform);
        string[] mine = ["navbar.position"];

        try
        {
            using (var saved = await first.AtAdministrationAsync(HttpMethod.Put, SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.radius", "round"), ("navbar.position", "scrolling"))))
            {
                saved.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("navbar.position", "fixed", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            // Another browser: a new sign-in, a new session and a new token, as the same person.
            var second = await Visitor.SignInAsync(platform, first.User);
            second.AccessToken.ShouldNotBe(first.AccessToken);

            using var one = await first.AtAdministrationAsync(HttpMethod.Get, Url);
            using var other = await second.AtAdministrationAsync(HttpMethod.Get, Url);
            var seenByFirst = await one.ReadJsonAsync();
            var seenBySecond = await other.ReadJsonAsync();

            seenBySecond.GetRawText().ShouldBe(seenByFirst.GetRawText());
            var values = SettingsKit.Map(seenBySecond.GetProperty("values"));
            values["layout.radius"].ShouldBe("round");
            values["navbar.position"].ShouldBe("fixed", "the lock was made after they chose, and applies on every device");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task Two_people_never_see_each_others_choices()
    {
        var ada = await SettingsKit.EveryoneAsync(platform);
        var grace = await SettingsKit.EveryoneAsync(platform);
        await SaveOwnAsync(ada, SettingsKit.Choices(("layout.fieldStyle", "outlined")));

        var seenByGrace = await ReadAsync(grace);

        seenByGrace.GetProperty("own").EnumerateObject().ShouldBeEmpty();
        SettingsKit.Map(seenByGrace.GetProperty("values"))["layout.fieldStyle"].ShouldNotBe("outlined");
        SettingsKit.Map((await ReadAsync(ada)).GetProperty("values"))["layout.fieldStyle"].ShouldBe("outlined");
    }

    [Fact]
    public async Task A_choice_that_the_registry_no_longer_stands_behind_is_not_shown_and_not_an_error()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        await SaveOwnAsync(person, SettingsKit.Choices(("layout.radius", "round"), ("appearance.mode", "dark")));

        // A value written by hand, as a retired choice would be: the column is JSON of text, and nothing else is checked on the way out.
        await AdminDb.ExecuteAsync(
            """UPDATE administration.user_preferences SET settings = '{"appearance.mode":"dark","layout.radius":"retired-word","retired.key":"x"}' WHERE user_id = @user AND NOT is_deleted""",
            ("user", person.UserId));

        var body = await ReadAsync(person);

        SettingsKit.Map(body.GetProperty("own")).ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark" });
        ShouldBeConsistent(body);
    }

    // ---- the first stage keeps working -------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_plain_read_of_the_persons_own_choices_still_answers_as_it_did_and_a_locked_choice_is_still_in_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["navbar.style"];

        try
        {
            await SaveOwnAsync(person, SettingsKit.Choices(("navbar.style", "solid")));
            (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("navbar.style", "glass", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var response = await person.GetAsync(SettingsKit.PreferencesUrl);

            (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{"navbar.style":"solid"}}""");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    // ---- the front door ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Through_the_gateway_the_application_reads_how_the_interface_looks_to_the_person()
    {
        var visitor = await Visitor.SignInAsync(platform);
        using (var saved = await visitor.ThroughTheGatewayAsync(HttpMethod.Put, SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.contentWidth", "wide"))))
        {
            saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var response = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, Url);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var body = await response.ReadJsonAsync();
        ShouldBeConsistent(body);
        SettingsKit.Map(body.GetProperty("values"))["layout.contentWidth"].ShouldBe("wide");
    }

    [Fact]
    public async Task A_session_that_has_ended_loses_access_like_to_everything_else()
    {
        var visitor = await Visitor.SignInAsync(platform);
        (await visitor.Identity.LogoutAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        HttpResponseMessage response;
        while (true)
        {
            response = await visitor.AtAdministrationAsync(HttpMethod.Get, Url);
            if (response.StatusCode == HttpStatusCode.Unauthorized || clock.Elapsed > TimeSpan.FromSeconds(5))
            {
                break;
            }

            response.Dispose();
            await Task.Delay(50, Ct);
        }

        using (response)
        {
            await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.session_revoked");
        }
    }
}
