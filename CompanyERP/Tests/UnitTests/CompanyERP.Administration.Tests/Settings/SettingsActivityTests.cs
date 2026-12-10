using System.Text.Json;
using CompanyERP.Administration.Application.Media;
using CompanyERP.Administration.Application.Settings;
using CompanyERP.Administration.Application.Themes;
using CompanyERP.Administration.Domain.Media;
using CompanyERP.Administration.Domain.Themes;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Activity;

namespace CompanyERP.Administration.Tests.Settings;

/// <summary>
/// The entries the settings of the organization write in the activity log: one for an action, in the module Settings, with the entity named after what changed, the record, its name,
/// a sentence a person can read, the old and the new values, and nothing a person must not read: no secret and never the content of a file.
/// </summary>
public sealed class SettingsActivityTests
{
    private static string Text(JsonElement? element) => element?.GetRawText() ?? string.Empty;

    [Fact]
    public void An_entry_of_the_organizations_settings_is_a_ModifySettings_in_the_module_Settings_that_names_its_record()
    {
        var entry = SettingsActivity.Modified("Appearance", "OrganizationDefaults", "organization", "Organization defaults", "Changed the organization defaults: layout.radius (default round)", null, new { x = 1 });

        (entry.ActivityType, entry.ModuleName, entry.SectionName, entry.EntityName, entry.RecordId, entry.Label).ShouldBe(
            (ActivityTypes.ModifySettings, "Settings", "Appearance", "OrganizationDefaults", "organization", "Organization defaults"));
        entry.OldValues.ShouldBeNull();
        Text(entry.NewValues).ShouldBe("""{"x":1}""");
    }

    [Fact]
    public void A_description_that_would_not_fit_the_log_is_cut_with_an_ellipsis_and_a_name_too()
    {
        var entry = SettingsActivity.Modified("Appearance", "Theme", "1", new string('n', 500), new string('d', 2000), null, null);

        entry.ActionDescription.Length.ShouldBe(900);
        entry.ActionDescription.ShouldEndWith("…");
        entry.Label!.Length.ShouldBe(200);
    }

    // ---- themes ----------------------------------------------------------------------------------------------------------------

    private static Theme PersonalTheme() => Theme.CreatePersonal(42, "Ocean", "{}");

    [Fact]
    public void A_personal_theme_is_written_as_a_creation_an_update_and_a_deletion_the_way_a_persons_own_preferences_are()
    {
        var theme = PersonalTheme();
        var values = new SortedDictionary<string, string> { ["appearance.mode"] = "dark" };

        var created = ThemeActivity.Created(theme, values);
        var updated = ThemeActivity.Updated(theme, "Old name", new SortedDictionary<string, string>(), values);
        var deleted = ThemeActivity.Deleted(theme, values);

        created.ActivityType.ShouldBe(ActivityTypes.Create);
        created.ActionDescription.ShouldBe("Created Theme 'Ocean'");
        updated.ActivityType.ShouldBe(ActivityTypes.Update);
        updated.ActionDescription.ShouldBe("Updated Theme 'Ocean' (name, settings)");
        deleted.ActivityType.ShouldBe(ActivityTypes.Delete);
        deleted.ActionDescription.ShouldBe("Deleted Theme 'Ocean'");

        foreach (var entry in new[] { created, updated, deleted })
        {
            (entry.ModuleName, entry.SectionName, entry.EntityName, entry.Label).ShouldBe(("Settings", "Appearance", "Theme", "Ocean"));
        }
    }

    [Fact]
    public void An_organization_theme_is_written_as_ModifySettings_with_the_entity_named_after_what_it_is()
    {
        var theme = Theme.CreateOrganization("Corporate", "{}");
        var values = new SortedDictionary<string, string> { ["appearance.primary"] = "#112233" };

        var created = ThemeActivity.Created(theme, values);
        var updated = ThemeActivity.Updated(theme, "Corporate", new SortedDictionary<string, string>(), values);
        var deleted = ThemeActivity.Deleted(theme, values);

        created.ActionDescription.ShouldBe("Created the organization theme 'Corporate'");
        updated.ActionDescription.ShouldBe("Changed the organization theme 'Corporate' (settings)");
        deleted.ActionDescription.ShouldBe("Deleted the organization theme 'Corporate'");

        foreach (var entry in new[] { created, updated, deleted })
        {
            (entry.ActivityType, entry.ModuleName, entry.SectionName, entry.EntityName, entry.Label).ShouldBe((ActivityTypes.ModifySettings, "Settings", "Appearance", "OrganizationTheme", "Corporate"));
        }
    }

    [Fact]
    public void An_update_holds_what_changed_and_only_that()
    {
        var theme = PersonalTheme();
        var oldValues = new SortedDictionary<string, string> { ["appearance.mode"] = "dark" };
        var newValues = new SortedDictionary<string, string> { ["appearance.mode"] = "light" };

        var settingsOnly = ThemeActivity.Updated(theme, "Ocean", oldValues, newValues);
        var nameOnly = ThemeActivity.Updated(theme, "Sea", oldValues, oldValues);

        Text(settingsOnly.OldValues).ShouldBe("""{"values":{"appearance.mode":"dark"}}""");
        Text(settingsOnly.NewValues).ShouldBe("""{"values":{"appearance.mode":"light"}}""");
        Text(nameOnly.OldValues).ShouldBe("""{"name":"Sea"}""", "the old name is the one passed in, the new is the theme's: here they were swapped on purpose to prove which is which");
        Text(nameOnly.NewValues).ShouldBe("""{"name":"Ocean"}""");
        nameOnly.ActionDescription.ShouldBe("Updated Theme 'Ocean' (name)");
    }

    // ---- images ----------------------------------------------------------------------------------------------------------------

    private static MediaAsset Asset(string fileName) => MediaAsset.Create("login-logo", fileName, "image/png", 2345, new string('a', 64), 512, 128, new string('b', 32));

    [Fact]
    public void An_upload_says_what_describes_the_image_and_never_what_is_in_it()
    {
        var entry = MediaActivity.Replaced(MediaPurposes.Logo, Asset("acme.png"), null);

        (entry.ActivityType, entry.ModuleName, entry.SectionName, entry.EntityName, entry.Label).ShouldBe((ActivityTypes.ModifySettings, "Settings", "LoginPage", "MediaAsset", "Login logo 'acme.png'"));
        entry.ActionDescription.ShouldBe("Set the login logo to 'acme.png (512 x 128 pixels, 2.3 KB)'");
        entry.OldValues.ShouldBeNull();

        var described = entry.NewValues!.Value;
        described.EnumerateObject().Select(property => property.Name).ShouldBe(["assetId", "purpose", "fileName", "contentType", "size", "width", "height", "sha256"]);
        described.GetProperty("fileName").GetString().ShouldBe("acme.png");
        described.GetProperty("size").GetInt64().ShouldBe(2345);
    }

    [Fact]
    public void A_replacement_says_what_it_replaced()
    {
        var entry = MediaActivity.Replaced(MediaPurposes.Logo, Asset("new.png"), Asset("old.png"));

        entry.ActionDescription.ShouldBe("Replaced the login logo 'old.png' with 'new.png (512 x 128 pixels, 2.3 KB)'");
        entry.OldValues!.Value.GetProperty("fileName").GetString().ShouldBe("old.png");
        entry.NewValues!.Value.GetProperty("fileName").GetString().ShouldBe("new.png");
    }

    [Fact]
    public void A_size_in_a_sentence_is_read_by_a_person()
    {
        MediaMapping.SizeText(880).ShouldBe("880 bytes");
        MediaMapping.SizeText(1024).ShouldBe("1 KB");
        MediaMapping.SizeText(1536).ShouldBe("1.5 KB");
        MediaMapping.SizeText(1024 * 1024).ShouldBe("1 MB");
        MediaMapping.SizeText(4_194_304 + 1).ShouldBe("4 MB");
        MediaMapping.SizeText(1_572_864).ShouldBe("1.5 MB");
    }

    [Fact]
    public void An_image_is_served_under_its_id_and_nothing_else()
    {
        MediaMapping.UrlOf(1234).ShouldBe("/api/v1/public/media/1234");
    }

    [Fact]
    public void Nothing_of_the_ones_above_would_be_taken_for_a_secret_by_the_log_so_what_a_person_reads_is_what_was_written()
    {
        // The Audit service redacts any value whose key looks like a password, token, key, cookie or connection string. None of the keys of these entries does.
        string[] keys = ["assetId", "purpose", "fileName", "contentType", "size", "width", "height", "sha256", "name", "values", "value", "locked", "headline", "message", "accentColor", "backgroundColor", "logo", "background"];
        string[] sensitive = ["password", "passwd", "secret", "token", "apikey", "authorization", "cookie", "connectionstring", "credential", "privatekey", "signingkey"];

        foreach (var key in keys)
        {
            sensitive.Any(fragment => key.Contains(fragment, StringComparison.OrdinalIgnoreCase)).ShouldBeFalse(key);
        }
    }
}
