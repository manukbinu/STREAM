using System.Globalization;
using System.Text.Json;
using CompanyERP.Administration.Tests.Support;
using CompanyERP.Contracts.Activity;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What the settings of the organization write in the activity log: one <c>ModifySettings</c> entry for each action, in the module Settings, with the entity named after what changed, the record and
/// its name, a sentence a person can read, and the old and new values: and no secret and no file content. A person's own themes are written the way their own preferences are. Read from the real log,
/// after the real outboxes have delivered.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class SettingsActivityLogTests(PlatformFixture platform)
{
    private Task<List<Seen>> DuringAsync(Func<Task> action) => ActivityWatch.DuringAsync(platform, action);

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
            return response.Content.Headers.ContentLength is 0 || status == HttpStatusCode.NoContent ? default : await response.ReadJsonAsync();
        }
    }

    private static string Id(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The log keeps JSON as jsonb, which keeps neither the order of the keys nor the spacing: what is compared is what was said, not how it is spelt.</summary>
    private static string[] Names(JsonElement? element) => [.. element!.Value.EnumerateObject().Select(property => property.Name)];

    private static (string? Value, bool Locked) Say(JsonElement setting) => (setting.GetProperty("value").GetString(), setting.GetProperty("locked").GetBoolean());

    private static string ThemeBody(string name, string valuesJson, uint? version = null, string? scope = null) =>
        $"{{\"name\":{JsonSerializer.Serialize(name)},\"values\":{valuesJson}{(scope is null ? string.Empty : $",\"scope\":\"{scope}\"")}{(version is null ? string.Empty : $",\"version\":{version}")}}}";

    /// <summary>What every entry of the organization's settings has in common, checked once.</summary>
    private static void ShouldBeAnEntryOfTheSettings(Seen entry, long by, string section, string entity)
    {
        (entry.Type, entry.Module, entry.Section, entry.Entity, entry.UserId).ShouldBe((ActivityTypes.ModifySettings, "Settings", section, entity, by));
        (entry.CompanyId, entry.BranchId, entry.PeriodId).ShouldBe((null, null, null), "the settings are the organization's, not a company's");
        entry.Label("record").ShouldNotBeNullOrWhiteSpace("every entry names its record");
        entry.Description.ShouldNotBeNullOrWhiteSpace();
        entry.Description.Length.ShouldBeLessThanOrEqualTo(1000);
    }

    // ---- the organization's defaults and locks ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Saving_the_organizations_defaults_is_one_entry_with_the_old_and_the_new_of_each_setting_that_changed_and_nothing_for_what_did_not()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["layout.radius", "navbar.height", "sidebar.style"];

        try
        {
            var first = (await DuringAsync(async () =>
                await OkAsync(await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("layout.radius", "round", true), ("navbar.height", "tall", false)))))).ShouldHaveSingleItem();

            ShouldBeAnEntryOfTheSettings(first, administrator.UserId, "Appearance", "OrganizationDefaults");
            first.RecordId.ShouldBe("organization");
            first.Label("record").ShouldBe("Organization defaults");
            first.Description.ShouldBe("Changed the organization defaults: layout.radius (default round, locked), navbar.height (default tall)");
            first.Old!.Value.GetProperty("layout.radius").ValueKind.ShouldBe(JsonValueKind.Null, "nothing was said about it before");
            Say(first.New!.Value.GetProperty("layout.radius")).ShouldBe(("round", true));
            Say(first.New!.Value.GetProperty("navbar.height")).ShouldBe(("tall", false));

            // One setting changes, one is added, one is left alone, one is taken away: only the three that changed are in the entry.
            var second = (await DuringAsync(async () =>
                await OkAsync(await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("layout.radius", "sharp", true), ("sidebar.style", "solid", false)))))).ShouldHaveSingleItem();

            second.Description.ShouldBe("Changed the organization defaults: layout.radius (default sharp, locked), navbar.height (no longer set), sidebar.style (default solid)");
            Names(second.Old).ShouldBe(["layout.radius", "navbar.height", "sidebar.style"], ignoreOrder: true);
            Say(second.Old!.Value.GetProperty("layout.radius")).ShouldBe(("round", true));
            second.Old!.Value.GetProperty("sidebar.style").ValueKind.ShouldBe(JsonValueKind.Null);
            second.New!.Value.GetProperty("navbar.height").ValueKind.ShouldBe(JsonValueKind.Null);

            // A lock that is lifted, and nothing else.
            var third = (await DuringAsync(async () =>
                await OkAsync(await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("layout.radius", "sharp", false), ("sidebar.style", "solid", false)))))).ShouldHaveSingleItem();

            third.Description.ShouldBe("Changed the organization defaults: layout.radius (default sharp)");
            Names(third.Old).ShouldBe(["layout.radius"]);
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task A_save_that_changes_nothing_a_save_that_is_refused_and_a_read_write_nothing()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["layout.iconSize"];

        try
        {
            (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("layout.iconSize", "large", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            var seen = await DuringAsync(async () =>
            {
                (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("layout.iconSize", "large", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);
                (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("layout.iconSize", "huge", true)))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
                (await administrator.GetAsync(SettingsKit.DefaultsUrl)).StatusCode.ShouldBe(HttpStatusCode.OK);
                (await person.GetAsync(SettingsKit.AppearanceUrl)).StatusCode.ShouldBe(HttpStatusCode.OK);
                (await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.iconSize", "small")))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
                (await person.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("layout.iconSize", "small", false)))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            });

            seen.ShouldBeEmpty();
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task A_persons_own_appearance_choices_stay_what_they_were_a_creation_an_update_and_a_deletion_of_their_preferences()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        var seen = await DuringAsync(async () =>
        {
            (await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.radius", "round")))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.radius", "sharp")))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await person.DeleteAsync(SettingsKit.PreferencesUrl)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        });

        seen.Select(entry => entry.Type).ShouldBe([ActivityTypes.Create, ActivityTypes.Update, ActivityTypes.Delete]);
        seen.ShouldAllBe(entry => entry.Module == "Settings" && entry.Section == "Appearance" && entry.Entity == "UserPreference" && entry.UserId == person.UserId);
    }

    // ---- themes --------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_organizations_themes_are_written_as_ModifySettings_one_entry_for_each_making_changing_and_deleting_with_the_theme_as_the_record()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var name = $"Corporate {Guid.NewGuid():N}"[..18];
        JsonElement theme = default;

        try
        {
            var created = (await DuringAsync(async () =>
                theme = await OkAsync(await administrator.PostAsync(SettingsKit.ThemesUrl, ThemeBody(name, """{"appearance.primary":"#112233"}""", scope: "organization")), HttpStatusCode.Created))).ShouldHaveSingleItem();

            ShouldBeAnEntryOfTheSettings(created, administrator.UserId, "Appearance", "OrganizationTheme");
            (created.RecordId, created.Label("record"), created.Description).ShouldBe((Id(theme.Id()), name, $"Created the organization theme '{name}'"));
            created.Old.ShouldBeNull();
            created.New!.Value.GetProperty("name").GetString().ShouldBe(name);
            created.New!.Value.GetProperty("values").GetProperty("appearance.primary").GetString().ShouldBe("#112233");

            var renamed = $"Corporate {Guid.NewGuid():N}"[..18];
            var changed = (await DuringAsync(async () =>
                theme = await OkAsync(await administrator.PutAsync($"{SettingsKit.ThemesUrl}/{theme.Id()}", ThemeBody(renamed, """{"appearance.primary":"#445566"}""", theme.Version()))))).ShouldHaveSingleItem();

            ShouldBeAnEntryOfTheSettings(changed, administrator.UserId, "Appearance", "OrganizationTheme");
            changed.Description.ShouldBe($"Changed the organization theme '{renamed}' (name, settings)");
            changed.Old!.Value.GetProperty("name").GetString().ShouldBe(name);
            changed.New!.Value.GetProperty("name").GetString().ShouldBe(renamed);
            changed.Old!.Value.GetProperty("values").GetProperty("appearance.primary").GetString().ShouldBe("#112233");
            changed.New!.Value.GetProperty("values").GetProperty("appearance.primary").GetString().ShouldBe("#445566");

            var deleted = (await DuringAsync(async () =>
                await OkAsync(await administrator.DeleteAsync($"{SettingsKit.ThemesUrl}/{theme.Id()}"), HttpStatusCode.NoContent))).ShouldHaveSingleItem();

            ShouldBeAnEntryOfTheSettings(deleted, administrator.UserId, "Appearance", "OrganizationTheme");
            deleted.Description.ShouldBe($"Deleted the organization theme '{renamed}'");
            deleted.Old!.Value.GetProperty("name").GetString().ShouldBe(renamed);
            deleted.New.ShouldBeNull();

            // Everything said about one theme is found by the theme's record.
            var history = await AuditProbe.ReadAsync(
                platform,
                AuditProbe.HistoryOf("OrganizationTheme", Id(theme.Id())),
                (await AdminPerson.CreateAsync(platform, CompanyERP.Contracts.Authorization.PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View)).Token);
            history.EnumerateArray().Select(entry => entry.StringProperty("activityType")).ShouldBe(["ModifySettings", "ModifySettings", "ModifySettings"]);
        }
        finally
        {
            if (theme.ValueKind == JsonValueKind.Object)
            {
                await SettingsKit.ForgetThemesAsync(theme.Id());
            }
        }
    }

    [Fact]
    public async Task A_persons_own_themes_are_written_the_way_their_own_preferences_are_a_creation_an_update_and_a_deletion_that_name_the_theme()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var name = $"Ocean {Guid.NewGuid():N}"[..14];
        JsonElement theme = default;

        var created = (await DuringAsync(async () =>
            theme = await OkAsync(await person.PostAsync(SettingsKit.ThemesUrl, ThemeBody(name, """{"appearance.mode":"dark"}""")), HttpStatusCode.Created))).ShouldHaveSingleItem();
        var changed = (await DuringAsync(async () =>
            theme = await OkAsync(await person.PutAsync($"{SettingsKit.ThemesUrl}/{theme.Id()}", ThemeBody(name, """{"appearance.mode":"light"}""", theme.Version()))))).ShouldHaveSingleItem();
        var deleted = (await DuringAsync(async () =>
            await OkAsync(await person.DeleteAsync($"{SettingsKit.ThemesUrl}/{theme.Id()}"), HttpStatusCode.NoContent))).ShouldHaveSingleItem();

        (created.Type, changed.Type, deleted.Type).ShouldBe((ActivityTypes.Create, ActivityTypes.Update, ActivityTypes.Delete));
        foreach (var entry in new[] { created, changed, deleted })
        {
            (entry.Module, entry.Section, entry.Entity, entry.RecordId, entry.UserId).ShouldBe(("Settings", "Appearance", "Theme", Id(theme.Id()), person.UserId));
            entry.Label("record").ShouldBe(name);
            (entry.CompanyId, entry.BranchId, entry.PeriodId).ShouldBe((null, null, null));
        }

        created.Description.ShouldBe($"Created Theme '{name}'");
        changed.Description.ShouldBe($"Updated Theme '{name}' (settings)");
        changed.Old!.Value.GetProperty("values").GetProperty("appearance.mode").GetString().ShouldBe("dark");
        changed.New!.Value.GetProperty("values").GetProperty("appearance.mode").GetString().ShouldBe("light");
        deleted.Description.ShouldBe($"Deleted Theme '{name}'");
    }

    [Fact]
    public async Task A_theme_that_is_refused_a_name_that_is_taken_and_a_save_that_changes_nothing_write_nothing()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var name = $"Ocean {Guid.NewGuid():N}"[..14];
        var theme = await OkAsync(await person.PostAsync(SettingsKit.ThemesUrl, ThemeBody(name, """{"appearance.mode":"dark"}""")), HttpStatusCode.Created);

        var seen = await DuringAsync(async () =>
        {
            (await person.PostAsync(SettingsKit.ThemesUrl, ThemeBody(name, "{}"))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await person.PostAsync(SettingsKit.ThemesUrl, ThemeBody("Bad", """{"appearance.mode":"blue"}"""))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await person.PutAsync($"{SettingsKit.ThemesUrl}/{theme.Id()}", ThemeBody(name, """{"appearance.mode":"dark"}""", theme.Version()))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await person.PutAsync($"{SettingsKit.ThemesUrl}/{theme.Id()}", ThemeBody(name, "{}", theme.Version() + 1))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await person.GetAsync(SettingsKit.ThemesUrl)).StatusCode.ShouldBe(HttpStatusCode.OK);
        });

        seen.ShouldBeEmpty();
    }

    // ---- the sign-in page ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Changing_the_login_page_is_one_entry_with_only_what_changed_and_nothing_when_nothing_did()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        await SettingsKit.ForgetLoginPageAsync();

        try
        {
            var first = (await DuringAsync(async () =>
                await OkAsync(await administrator.PutAsync(SettingsKit.LoginPageUrl, """{"headline":"Welcome","message":"Hello","accentColor":"#1A73E8"}""")))).ShouldHaveSingleItem();

            ShouldBeAnEntryOfTheSettings(first, administrator.UserId, "LoginPage", "LoginPage");
            first.Label("record").ShouldBe("Login page");
            first.Description.ShouldBe("Changed the login page (headline, message, accent colour)");
            Names(first.Old).ShouldBe(["accentColor", "headline", "message"], ignoreOrder: true);
            first.New!.Value.GetProperty("accentColor").GetString().ShouldBe("#1a73e8");

            var second = (await DuringAsync(async () =>
                await OkAsync(await administrator.PutAsync(SettingsKit.LoginPageUrl, """{"headline":"Welcome back","message":"Hello","accentColor":"#1a73e8"}""")))).ShouldHaveSingleItem();

            second.Description.ShouldBe("Changed the login page (headline)");
            Names(second.Old).ShouldBe(["headline"]);
            second.Old!.Value.GetProperty("headline").GetString().ShouldBe("Welcome");
            Names(second.New).ShouldBe(["headline"]);
            second.New!.Value.GetProperty("headline").GetString().ShouldBe("Welcome back");
            second.RecordId.ShouldBe(first.RecordId, "the one record of the one page");

            (await DuringAsync(async () =>
                await OkAsync(await administrator.PutAsync(SettingsKit.LoginPageUrl, """{"headline":"Welcome back","message":"Hello","accentColor":"#1a73e8"}""")))).ShouldBeEmpty();
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task Uploading_a_picture_is_one_entry_that_describes_the_picture_and_what_it_replaced_and_never_what_is_in_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var png = ImageSamples.Png();
        var jpeg = ImageSamples.Jpeg();
        JsonElement first = default;
        JsonElement second = default;

        try
        {
            var added = (await DuringAsync(async () => first = await OkAsync(await SettingsKit.UploadAsync(platform, administrator, png, "login-logo", "acme.png"), HttpStatusCode.Created))).ShouldHaveSingleItem();

            ShouldBeAnEntryOfTheSettings(added, administrator.UserId, "LoginPage", "MediaAsset");
            (added.RecordId, added.Label("record")).ShouldBe((Id(first.Id()), "Login logo 'acme.png'"));
            added.Description.ShouldBe("Set the login logo to 'acme.png (16 x 8 pixels, 421 bytes)'");
            added.Old.ShouldBeNull();
            Names(added.New).ShouldBe(["assetId", "purpose", "fileName", "contentType", "size", "width", "height", "sha256"], ignoreOrder: true);
            added.New!.Value.GetProperty("sha256").GetString().ShouldBe(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(png)));

            var replaced = (await DuringAsync(async () => second = await OkAsync(await SettingsKit.UploadAsync(platform, administrator, jpeg, "login-logo", "new.jpg"), HttpStatusCode.Created))).ShouldHaveSingleItem();

            replaced.Description.ShouldBe("Replaced the login logo 'acme.png' with 'new.jpg (16 x 8 pixels, 813 bytes)'");
            replaced.Old!.Value.GetProperty("assetId").GetInt64().ShouldBe(first.Id());
            replaced.New!.Value.GetProperty("assetId").GetInt64().ShouldBe(second.Id());
            replaced.RecordId.ShouldBe(Id(second.Id()));

            // Nothing of the file itself, in any form, is in what the log keeps.
            foreach (var entry in new[] { added, replaced })
            {
                var everything = entry.Description + entry.Old?.GetRawText() + entry.New?.GetRawText() + entry.Metadata?.GetRawText();
                everything.Length.ShouldBeLessThan(1500);
                everything.ShouldNotContain(Convert.ToBase64String(png[..40]));
                everything.ShouldNotContain(Convert.ToBase64String(jpeg[..40]));
            }
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_refused_upload_writes_nothing_and_taking_a_picture_off_the_page_is_one_entry_of_the_page_that_says_what_was_taken_off()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        await SettingsKit.ForgetLoginPageAsync();

        try
        {
            JsonElement logo = default;
            var refused = await DuringAsync(async () =>
            {
                (await SettingsKit.UploadAsync(platform, administrator, ImageSamples.Gif())).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
                (await SettingsKit.UploadAsync(platform, administrator, ImageSamples.Png(), "nonsense")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            });
            refused.ShouldBeEmpty();

            await DuringAsync(async () => logo = await OkAsync(await SettingsKit.UploadAsync(platform, administrator, ImageSamples.Png(), "login-logo", "acme.png"), HttpStatusCode.Created));

            var taken = (await DuringAsync(async () => await OkAsync(await administrator.PutAsync(SettingsKit.LoginPageUrl, "{}")))).ShouldHaveSingleItem();

            ShouldBeAnEntryOfTheSettings(taken, administrator.UserId, "LoginPage", "LoginPage");
            taken.Description.ShouldBe("Changed the login page (logo removed)");
            taken.Old!.Value.GetProperty("logo").GetProperty("assetId").GetInt64().ShouldBe(logo.Id());
            taken.Old!.Value.GetProperty("logo").GetProperty("fileName").GetString().ShouldBe("acme.png");
            taken.New!.Value.GetProperty("logo").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    // ---- no secrets ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Nothing_these_entries_hold_is_a_key_the_audit_service_would_take_for_a_secret_so_every_value_is_in_the_log_as_it_was_written()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["layout.cardStyle"];

        try
        {
            var seen = await DuringAsync(async () =>
            {
                (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("layout.cardStyle", "flat", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);
                (await administrator.PutAsync(SettingsKit.LoginPageUrl, """{"headline":"Hello"}""")).StatusCode.ShouldBe(HttpStatusCode.OK);
                (await SettingsKit.UploadAsync(platform, administrator, ImageSamples.Png())).StatusCode.ShouldBe(HttpStatusCode.Created);
            });

            seen.Count.ShouldBe(3);
            foreach (var entry in seen)
            {
                (entry.Old?.GetRawText() + entry.New?.GetRawText()).ShouldNotContain("[redacted]");
            }
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
            await SettingsKit.ForgetLoginPageAsync();
        }
    }
}
