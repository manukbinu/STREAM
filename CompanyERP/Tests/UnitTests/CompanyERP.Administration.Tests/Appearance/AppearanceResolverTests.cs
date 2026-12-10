using CompanyERP.Administration.Domain.Preferences;

namespace CompanyERP.Administration.Tests.Appearance;

/// <summary>
/// What a person sees, worked out from the application's own defaults, the organization's defaults and locks, and what the person chose: the one function that decides it, tested without a database.
/// </summary>
public sealed class AppearanceResolverTests
{
    private static readonly IReadOnlyDictionary<string, string> NoChoices = new Dictionary<string, string>();

    private static Dictionary<string, PolicyEntry> Policy(params (string Key, string? Value, bool Locked)[] entries) =>
        entries.ToDictionary(entry => entry.Key, entry => new PolicyEntry(entry.Value, entry.Locked), StringComparer.Ordinal);

    private static Dictionary<string, string> Own(params (string Key, string Value)[] choices) =>
        choices.ToDictionary(choice => choice.Key, choice => choice.Value, StringComparer.Ordinal);

    [Fact]
    public void With_nothing_said_by_anyone_a_person_gets_the_application_default_of_every_choice_and_no_colour()
    {
        var result = AppearanceResolver.Resolve(Policy(), NoChoices);

        result.Values.ShouldBe(PreferenceRegistry.SystemDefaults);
        result.Values.Count.ShouldBe(20);
        result.Values.Keys.ShouldNotContain("appearance.primary");
        result.Defaults.ShouldBeEmpty();
        result.Locked.ShouldBeEmpty();
        result.Own.ShouldBeEmpty();
    }

    [Fact]
    public void The_organizations_default_beats_the_application_default()
    {
        var result = AppearanceResolver.Resolve(Policy(("layout.radius", "round", false), ("appearance.primary", "#112233", false)), NoChoices);

        result.Values["layout.radius"].ShouldBe("round");
        result.Values["appearance.primary"].ShouldBe("#112233");
        result.Values["navbar.style"].ShouldBe("glass");
        result.Defaults.ShouldBe(new Dictionary<string, string> { ["appearance.primary"] = "#112233", ["layout.radius"] = "round" });
        result.Locked.ShouldBeEmpty();
    }

    [Fact]
    public void A_persons_own_choice_beats_the_organizations_default()
    {
        var result = AppearanceResolver.Resolve(Policy(("layout.radius", "round", false)), Own(("layout.radius", "sharp"), ("navbar.style", "solid")));

        result.Values["layout.radius"].ShouldBe("sharp");
        result.Values["navbar.style"].ShouldBe("solid");
        result.Own.ShouldBe(new Dictionary<string, string> { ["layout.radius"] = "sharp", ["navbar.style"] = "solid" });
        result.Defaults["layout.radius"].ShouldBe("round", "what the organization says is still told, so the person can go back to it");
    }

    [Fact]
    public void A_locked_setting_is_the_organizations_value_whatever_the_person_chose()
    {
        var result = AppearanceResolver.Resolve(Policy(("layout.radius", "round", true)), Own(("layout.radius", "sharp")));

        result.Values["layout.radius"].ShouldBe("round");
        result.Locked.ShouldBe(["layout.radius"]);
        result.Own["layout.radius"].ShouldBe("sharp", "what the person chose is not deleted: it is just not used while the lock lasts");
    }

    [Fact]
    public void A_locked_setting_with_no_value_of_the_organizations_is_the_application_default_whatever_the_person_chose()
    {
        var result = AppearanceResolver.Resolve(Policy(("layout.radius", null, true)), Own(("layout.radius", "sharp")));

        result.Values["layout.radius"].ShouldBe("default");
        result.Locked.ShouldBe(["layout.radius"]);
        result.Defaults.ShouldNotContainKey("layout.radius");
    }

    [Fact]
    public void A_locked_colour_with_no_value_is_no_colour_so_the_built_in_one_shows_whatever_the_person_chose()
    {
        var result = AppearanceResolver.Resolve(Policy(("appearance.accent", null, true)), Own(("appearance.accent", "#ff0000")));

        result.Values.ShouldNotContainKey("appearance.accent");
        result.Locked.ShouldBe(["appearance.accent"]);
        result.Own["appearance.accent"].ShouldBe("#ff0000");
    }

    [Fact]
    public void A_choice_made_before_the_lock_comes_back_when_the_lock_is_lifted()
    {
        var own = Own(("appearance.mode", "dark"));

        AppearanceResolver.Resolve(Policy(("appearance.mode", "light", true)), own).Values["appearance.mode"].ShouldBe("light");
        AppearanceResolver.Resolve(Policy(("appearance.mode", "light", false)), own).Values["appearance.mode"].ShouldBe("dark");
        AppearanceResolver.Resolve(Policy(), own).Values["appearance.mode"].ShouldBe("dark");
    }

    [Fact]
    public void Locks_and_defaults_come_in_key_order()
    {
        var result = AppearanceResolver.Resolve(
            Policy(("sidebar.state", "collapsed", true), ("appearance.mode", "light", true), ("layout.radius", null, true), ("navbar.style", "solid", false)),
            NoChoices);

        result.Locked.ShouldBe(["appearance.mode", "layout.radius", "sidebar.state"]);
        result.Defaults.Keys.ShouldBe(["appearance.mode", "navbar.style", "sidebar.state"]);
        result.Values.Keys.ShouldBe(result.Values.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void What_the_registry_no_longer_stands_behind_is_left_out_of_every_layer()
    {
        var result = AppearanceResolver.Resolve(
            Policy(("retired.key", "x", true), ("layout.radius", "gone", false), ("navbar.style", "gone", true)),
            Own(("retired.key", "y"), ("typography.scale", "gone"), ("appearance.mode", "dark")));

        result.Locked.ShouldBe(["navbar.style"], "a lock whose value was retired is still a lock: the setting stays the organization's, which now means the application default");
        result.Values["navbar.style"].ShouldBe("glass");
        result.Values["layout.radius"].ShouldBe("default");
        result.Values["typography.scale"].ShouldBe("default");
        result.Values["appearance.mode"].ShouldBe("dark");
        result.Defaults.ShouldBeEmpty();
        result.Own.ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark" });
    }

    [Fact]
    public void A_colour_is_kept_in_lower_case_wherever_it_comes_from()
    {
        var result = AppearanceResolver.Resolve(Policy(("appearance.primary", "#ABCDEF", false)), Own(("appearance.accent", "#FEDCBA")));

        result.Values["appearance.primary"].ShouldBe("#abcdef");
        result.Values["appearance.accent"].ShouldBe("#fedcba");
        result.Own["appearance.accent"].ShouldBe("#fedcba");
    }

    [Fact]
    public void The_locked_keys_are_the_ones_that_exist_and_are_locked()
    {
        var locked = AppearanceResolver.LockedKeys(Policy(("layout.radius", null, true), ("navbar.style", "solid", false), ("retired.key", null, true), ("appearance.mode", "dark", true)));

        locked.OrderBy(key => key, StringComparer.Ordinal).ShouldBe(["appearance.mode", "layout.radius"]);
    }

    // ---- the settings that cannot be locked: a lock stored for one is ignored -----------------------------------------------------------------

    [Theory]
    [InlineData("typography.scale", "large", "small", "default")]
    [InlineData("appearance.effects", "reduced", "off", "full")]
    public void A_lock_stored_for_an_accessibility_setting_is_ignored_the_person_keeps_the_choice_and_the_default_is_only_where_they_start(string key, string organization, string chosen, string system)
    {
        var withLock = AppearanceResolver.Resolve(Policy((key, organization, true)), Own((key, chosen)));
        var noChoice = AppearanceResolver.Resolve(Policy((key, organization, true)), NoChoices);

        withLock.Locked.ShouldNotContain(key);
        withLock.Values[key].ShouldBe(chosen, "locked or not, what the person chose is theirs");
        withLock.Own[key].ShouldBe(chosen);
        withLock.Defaults[key].ShouldBe(organization, "the default still counts: it is where a person who has chosen nothing starts");
        noChoice.Locked.ShouldNotContain(key);
        noChoice.Values[key].ShouldBe(organization);
        AppearanceResolver.Resolve(Policy(), NoChoices).Values[key].ShouldBe(system);
    }

    [Theory]
    [InlineData("typography.scale")]
    [InlineData("appearance.effects")]
    public void A_lock_with_no_value_stored_for_an_accessibility_setting_is_nothing_at_all(string key)
    {
        var result = AppearanceResolver.Resolve(Policy((key, null, true)), Own((key, key == "typography.scale" ? "larger" : "reduced")));

        result.Locked.ShouldBeEmpty();
        result.Defaults.ShouldBeEmpty();
        result.Values[key].ShouldBe(key == "typography.scale" ? "larger" : "reduced");
        AppearanceResolver.Sanitize(Policy((key, null, true))).ShouldBeEmpty("a row with a lock that does not count and no value says nothing");
        AppearanceResolver.LockedKeys(Policy((key, null, true), ("layout.radius", null, true))).OrderBy(name => name, StringComparer.Ordinal).ShouldBe(["layout.radius"]);
    }

    [Fact]
    public void The_policy_as_the_registry_stands_behind_it_keeps_the_value_of_an_accessibility_setting_and_drops_its_lock()
    {
        var kept = AppearanceResolver.Sanitize(Policy(("typography.scale", "large", true), ("layout.radius", "round", true)));

        kept["typography.scale"].ShouldBe(new PolicyEntry("large", false));
        kept["layout.radius"].ShouldBe(new PolicyEntry("round", true));
    }

    [Fact]
    public void The_policy_as_the_registry_stands_behind_it_is_in_key_order_and_drops_a_row_with_nothing_left()
    {
        var kept = AppearanceResolver.Sanitize(Policy(("navbar.style", "bad", false), ("layout.radius", "round", false), ("appearance.mode", "bad", true), ("zzz", "x", true)));

        kept.Keys.ShouldBe(["appearance.mode", "layout.radius"]);
        kept["appearance.mode"].ShouldBe(new PolicyEntry(null, true));
    }
}
