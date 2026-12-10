using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The text size (<c>typography.scale</c>) and the effects level (<c>appearance.effects</c>) are accessibility settings: the organization may give them a default, which is only where a person
/// starts, and may never lock them, so a person always keeps the choice of what they can read and bear. Through real HTTP and the real database. These are the two settings other tests also use for a
/// person's own choices, and the organization's policy is one for the whole test database: every test here takes what it set away again, in <c>finally</c>.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class NotLockableSettingsTests(PlatformFixture platform)
{
    private const string Url = SettingsKit.DefaultsUrl;
    private const string Message = "This is an accessibility setting, so people always keep the choice of it and it cannot be locked. You can still set a default for it.";

    private static readonly string[] Mine = ["typography.scale", "appearance.effects", "layout.radius"];

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return await response.ReadJsonAsync();
        }
    }

    private static async Task<JsonElement> StoredAsync(AdminPerson administrator) => (await ReadAsync(await administrator.GetAsync(Url))).GetProperty("settings");

    // ---- locking them is refused ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("typography.scale", "large")]
    [InlineData("appearance.effects", "reduced")]
    public async Task Locking_an_accessibility_setting_is_a_400_with_the_code_that_says_so_a_field_error_in_words_and_nothing_is_changed(string key, string value)
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.radius", "round", false)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var response = await administrator.PutAsync(Url, SettingsKit.Defaults((key, value, true), ("layout.radius", "sharp", true)));

            var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "settings.not_lockable");
            problem.FieldsOf().ShouldBe([$"settings.{key}"], "the setting that cannot be locked is named, and nothing else is");
            problem.FieldErrors($"settings.{key}").ShouldBe([Message]);
            problem.GetProperty("detail").GetString().ShouldBe("Some of these settings cannot be locked. They are accessibility settings: people always keep the choice of them. You can still set a default for them.");

            var stored = await StoredAsync(administrator);
            stored.TryGetProperty(key, out _).ShouldBeFalse("a refused save changes nothing");
            stored.GetProperty("layout.radius").GetProperty("value").GetString().ShouldBe("round", "the good entry in the same save is not kept either");
            stored.GetProperty("layout.radius").GetProperty("locked").GetBoolean().ShouldBeFalse();
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(Mine);
        }
    }

    [Fact]
    public async Task Both_accessibility_settings_are_named_at_once_and_a_lock_with_no_value_is_refused_the_same()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            using var both = await administrator.PutAsync(Url, SettingsKit.Defaults(("typography.scale", "large", true), ("appearance.effects", null, true)));
            using var empty = await administrator.PutAsync(Url, SettingsKit.Defaults(("appearance.effects", null, true)));

            var problem = await both.ProblemAsync(HttpStatusCode.BadRequest, "settings.not_lockable");
            problem.FieldsOf().ShouldBe(["settings.appearance.effects", "settings.typography.scale"]);
            (await empty.ProblemAsync(HttpStatusCode.BadRequest, "settings.not_lockable")).FieldsOf().ShouldBe(["settings.appearance.effects"]);
            (await StoredAsync(administrator)).TryGetProperty("appearance.effects", out _).ShouldBeFalse();
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(Mine);
        }
    }

    [Fact]
    public async Task A_lock_that_cannot_be_made_is_reported_beside_the_other_problems_of_the_save_under_its_own_code()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            using var response = await administrator.PutAsync(Url, SettingsKit.Defaults(("typography.scale", "large", true), ("layout.radius", "huge", false), ("nonsense", "x", false)));

            var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "settings.not_lockable");
            problem.FieldsOf().ShouldBe(["settings.layout.radius", "settings.nonsense", "settings.typography.scale"]);
            problem.FieldErrors("settings.layout.radius").ShouldBe(["Use one of: sharp, default, round."]);
            problem.FieldErrors("settings.nonsense").ShouldBe(["This setting does not exist."]);
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(Mine);
        }
    }

    [Fact]
    public async Task A_value_that_is_wrong_is_reported_as_wrong_and_not_as_a_lock_that_cannot_be_made()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        using var response = await administrator.PutAsync(Url, SettingsKit.Defaults(("typography.scale", "huge", true)));

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("settings.typography.scale").ShouldBe(["Use one of: small, default, large, larger."]);
    }

    [Fact]
    public async Task The_refusal_is_the_same_through_the_gateway()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        using var client = platform.Gateway.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Put, Url) { Content = new StringContent(SettingsKit.Defaults(("appearance.effects", "off", true)), System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", administrator.Token);

        using var response = await client.SendAsync(request, Ct);

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "settings.not_lockable")).FieldsOf().ShouldBe(["settings.appearance.effects"]);
    }

    // ---- a default is allowed -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_default_for_an_accessibility_setting_is_allowed_it_is_where_a_person_starts_and_the_setting_is_never_listed_as_locked()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);

        try
        {
            using var saved = await administrator.PutAsync(Url, SettingsKit.Defaults(("typography.scale", "large", false), ("appearance.effects", "reduced", false), ("layout.radius", "round", true)));
            saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));

            var stored = await StoredAsync(administrator);
            stored.GetProperty("typography.scale").GetRawText().ShouldContain("large");
            stored.GetProperty("typography.scale").GetProperty("locked").GetBoolean().ShouldBeFalse();
            stored.GetProperty("appearance.effects").GetProperty("value").GetString().ShouldBe("reduced");

            // A person who has chosen nothing starts there, and nothing about these two is locked.
            var starting = await ReadAsync(await person.GetAsync(SettingsKit.AppearanceUrl));
            var values = SettingsKit.Map(starting.GetProperty("values"));
            (values["typography.scale"], values["appearance.effects"]).ShouldBe(("large", "reduced"));
            SettingsKit.Map(starting.GetProperty("defaults")).ShouldContainKeyAndValue("typography.scale", "large");
            var locked = starting.GetProperty("locked").EnumerateArray().Select(key => key.GetString()).ToList();
            locked.ShouldNotContain("typography.scale");
            locked.ShouldNotContain("appearance.effects");
            locked.ShouldContain("layout.radius", "a setting that can be locked is still listed");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(Mine);
        }
    }

    [Fact]
    public async Task A_person_always_keeps_the_choice_of_the_text_size_and_the_effects_level_whatever_the_organization_defaulted_and_other_locks_still_hold()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("typography.scale", "small", false), ("appearance.effects", "full", false), ("layout.radius", "round", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var chosen = await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("typography.scale", "larger"), ("appearance.effects", "off")));
            chosen.StatusCode.ShouldBe(HttpStatusCode.OK, await chosen.Content.ReadAsStringAsync(Ct));
            (await chosen.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{"appearance.effects":"off","typography.scale":"larger"}}""");

            var effective = await ReadAsync(await person.GetAsync(SettingsKit.AppearanceUrl));
            var values = SettingsKit.Map(effective.GetProperty("values"));
            (values["typography.scale"], values["appearance.effects"]).ShouldBe(("larger", "off"), "their own choice wins over the organization's default");

            // A setting that can be locked, and is, still cannot be chosen.
            using var refused = await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("typography.scale", "larger"), ("layout.radius", "sharp")));
            (await refused.ProblemAsync(HttpStatusCode.BadRequest, "settings.locked")).FieldsOf().ShouldBe(["settings.layout.radius"]);
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(Mine);
        }
    }

    [Fact]
    public async Task A_default_for_one_of_them_is_one_entry_in_the_log_like_any_default_and_a_refused_lock_writes_nothing()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var refused = await ActivityWatch.DuringAsync(platform, async () =>
                (await administrator.PutAsync(Url, SettingsKit.Defaults(("typography.scale", "large", true)))).StatusCode.ShouldBe(HttpStatusCode.BadRequest));
            refused.ShouldBeEmpty();

            var seen = (await ActivityWatch.DuringAsync(platform, async () =>
                (await administrator.PutAsync(Url, SettingsKit.Defaults(("typography.scale", "large", false)))).StatusCode.ShouldBe(HttpStatusCode.OK))).ShouldHaveSingleItem();

            (seen.Type, seen.Module, seen.Entity, seen.UserId).ShouldBe((ActivityTypes.ModifySettings, "Settings", "OrganizationDefaults", administrator.UserId));
            seen.Description.ShouldBe("Changed the organization defaults: typography.scale (default large)");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(Mine);
        }
    }

    // ---- a lock that is stored anyway is ignored ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_lock_stored_for_one_of_them_cannot_exist_through_the_api_and_if_it_is_there_it_is_ignored_everywhere_and_a_save_clears_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);

        try
        {
            // As a database client, or a version of the application that did not know better, might have left it.
            await AdminDb.ExecuteAsync(
                """
                INSERT INTO administration.appearance_policies (id, setting_key, default_value, is_locked, created_by, created_at) VALUES
                  (nextval('administration.id_hilo'), 'typography.scale', 'large', true, 1, now()),
                  (nextval('administration.id_hilo'), 'appearance.effects', NULL, true, 1, now())
                """);

            // Ignored for the person: not listed as locked, their own choice is theirs, and they may keep choosing.
            using (var chosen = await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("typography.scale", "small"), ("appearance.effects", "off"))))
            {
                chosen.StatusCode.ShouldBe(HttpStatusCode.OK, await chosen.Content.ReadAsStringAsync(Ct));
            }

            var effective = await ReadAsync(await person.GetAsync(SettingsKit.AppearanceUrl));
            var values = SettingsKit.Map(effective.GetProperty("values"));
            (values["typography.scale"], values["appearance.effects"]).ShouldBe(("small", "off"));
            var locked = effective.GetProperty("locked").EnumerateArray().Select(key => key.GetString()).ToList();
            locked.ShouldNotContain("typography.scale");
            locked.ShouldNotContain("appearance.effects");
            SettingsKit.Map(effective.GetProperty("defaults")).ShouldContainKeyAndValue("typography.scale", "large");

            // Ignored for the administrator too: the value is still the default it was, and the lock is not shown.
            var stored = await StoredAsync(administrator);
            stored.GetProperty("typography.scale").GetProperty("locked").GetBoolean().ShouldBeFalse();
            stored.GetProperty("typography.scale").GetProperty("value").GetString().ShouldBe("large");
            stored.TryGetProperty("appearance.effects", out _).ShouldBeFalse("a lock with no value, that does not count, says nothing");

            // Saving the defaults replaces what is stored, the stale lock with it.
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("typography.scale", "large", false)))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await AdminDb.RowsAsync("SELECT is_locked::text FROM administration.appearance_policies WHERE setting_key = 'typography.scale' AND NOT is_deleted"))[0][0].ShouldBe("false");
            (await AdminDb.RowsAsync("SELECT count(*) FROM administration.appearance_policies WHERE setting_key = 'appearance.effects' AND NOT is_deleted"))[0][0].ShouldBe("0");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(Mine);
        }
    }
}
