using System.Text.Json;
using CompanyERP.Administration.Domain.Preferences;

namespace CompanyERP.Administration.Tests.Preferences;

/// <summary>
/// The settings of Stage 8, key by key, as the contract lists them: the words each choice has, the colours, what applies when nobody has chosen, and which settings a theme may hold. What the registry
/// accepts is the whole of what the server will ever store for a setting: no raw CSS, no font name of the client's choosing, no address.
/// </summary>
public sealed class PreferenceRegistryContractTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static string Quoted(string value) => JsonSerializer.Serialize(value);

    private static PreferenceCheck Check(string key, string valueJson) =>
        PreferenceRegistry.Check(new Dictionary<string, JsonElement?>(StringComparer.Ordinal) { [key] = Json(valueJson) });

    /// <summary>Every choice of the contract: the key, the words it may be, and what applies when nobody has chosen.</summary>
    public static TheoryData<string, string[], string> Choices => new()
    {
        { "appearance.mode", ["light", "dark", "system"], "system" },
        { "appearance.density", ["comfortable", "compact"], "comfortable" },
        { "appearance.effects", ["full", "reduced", "off"], "full" },
        { "appearance.depth", ["subtle", "default", "strong"], "default" },
        { "typography.family", ["system", "inter", "source-sans-3", "noto-sans", "open-sans", "nunito-sans"], "system" },
        { "typography.scale", ["small", "default", "large", "larger"], "default" },
        { "typography.weight", ["regular", "medium"], "regular" },
        { "navbar.style", ["glass", "solid"], "glass" },
        { "navbar.height", ["compact", "default", "tall"], "default" },
        { "navbar.position", ["fixed", "scrolling"], "fixed" },
        { "sidebar.state", ["expanded", "collapsed", "overlay"], "expanded" },
        { "sidebar.position", ["start", "end"], "start" },
        { "sidebar.style", ["glass", "solid"], "glass" },
        { "layout.contentWidth", ["narrow", "default", "wide", "full"], "default" },
        { "layout.radius", ["sharp", "default", "round"], "default" },
        { "layout.cardStyle", ["raised", "flat"], "raised" },
        { "layout.buttonStyle", ["raised", "flat"], "raised" },
        { "layout.tableStyle", ["plain", "striped"], "plain" },
        { "layout.iconSize", ["small", "default", "large"], "default" },
        { "layout.fieldStyle", ["inset", "outlined"], "inset" },
    };

    public static readonly string[] Colours =
        ["appearance.primary", "appearance.secondary", "appearance.accent", "appearance.background", "appearance.text"];

    [Theory]
    [MemberData(nameof(Choices))]
    public void Every_choice_has_exactly_the_words_of_the_contract_in_that_order_and_the_default_it_names(string key, string[] words, string systemDefault)
    {
        PreferenceRegistry.TryGet(key, out var definition).ShouldBeTrue();

        definition!.Kind.ShouldBe(PreferenceKind.Choice);
        definition.Choices.ShouldBe(words);
        definition.SystemDefault.ShouldBe(systemDefault);
        words.ShouldContain(systemDefault, "what applies when nobody has chosen is one of the choices");
        PreferenceRegistry.SystemDefaults[key].ShouldBe(systemDefault);
    }

    [Theory]
    [MemberData(nameof(Choices))]
    public void Every_word_of_every_choice_is_accepted_and_nothing_else_is(string key, string[] words, string systemDefault)
    {
        _ = systemDefault;

        foreach (var word in words)
        {
            Check(key, Quoted(word)).Accepted.ShouldBe(new Dictionary<string, string> { [key] = word });
        }

        foreach (var wrong in new[] { "", " ", "blue", "Default", words[0].ToUpperInvariant(), words[0] + " ", " " + words[0], words[0] + "\n", "url(javascript:alert(1))", "https://example.com/font.woff2", "Comic Sans" })
        {
            var check = Check(key, Quoted(wrong));
            check.IsValid.ShouldBeFalse($"{key}: '{wrong}'");
            check.Problems[key].ShouldBe($"Use one of: {string.Join(", ", words)}.");
        }
    }

    [Fact]
    public void There_are_five_colours_and_each_is_a_colour_with_no_value_of_its_own()
    {
        foreach (var key in Colours)
        {
            PreferenceRegistry.TryGet(key, out var definition).ShouldBeTrue(key);
            definition!.Kind.ShouldBe(PreferenceKind.Colour, key);
            definition.Choices.ShouldBeEmpty();
            definition.SystemDefault.ShouldBeNull(key);
            PreferenceRegistry.SystemDefaults.ContainsKey(key).ShouldBeFalse(key);
        }
    }

    [Theory]
    [InlineData("appearance.primary")]
    [InlineData("appearance.secondary")]
    [InlineData("appearance.accent")]
    [InlineData("appearance.background")]
    [InlineData("appearance.text")]
    public void Every_colour_is_hash_and_six_hexadecimal_digits_kept_in_lower_case_and_never_anything_else(string key)
    {
        Check(key, Quoted("#1A73E8")).Accepted[key].ShouldBe("#1a73e8");
        Check(key, Quoted("#000000")).IsValid.ShouldBeTrue();

        foreach (var wrong in new[] { "#fff", "fff", "1a73e8", "#1a73e8ff", "red", "rgb(1,2,3)", "hsl(0,0%,0%)", "var(--x)", "url(x)", "#1a73e8; color: red", "#12345g", "", " #1a73e8", "#1a73e8\n" })
        {
            var check = Check(key, Quoted(wrong));
            check.IsValid.ShouldBeFalse($"{key}: '{wrong}'");
            check.Problems[key].ShouldContain("#");
        }
    }

    [Fact]
    public void The_five_original_keys_are_still_there_with_their_words_for_everyone_who_saved_them_before_Stage_8()
    {
        string[] original = ["appearance.mode", "appearance.density", "appearance.effects", "appearance.primary", "typography.scale"];

        foreach (var key in original)
        {
            PreferenceRegistry.TryGet(key, out _).ShouldBeTrue(key);
        }

        PreferenceRegistry.Sanitize(new Dictionary<string, string>
        {
            ["appearance.mode"] = "dark",
            ["appearance.density"] = "compact",
            ["appearance.effects"] = "reduced",
            ["appearance.primary"] = "#ABCDEF",
            ["typography.scale"] = "large",
        }).Count.ShouldBe(5);
    }

    // ---- themes -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_theme_may_hold_the_colours_the_mode_the_depth_and_the_effects_level_and_nothing_else()
    {
        PreferenceRegistry.Definitions.Where(definition => definition.InThemes).Select(definition => definition.Key).ShouldBe(
        [
            "appearance.accent", "appearance.background", "appearance.depth", "appearance.effects", "appearance.mode", "appearance.primary", "appearance.secondary", "appearance.text",
        ]);
    }

    [Fact]
    public void Checking_the_settings_of_a_theme_accepts_what_a_theme_may_hold_and_refuses_the_rest_by_name()
    {
        var check = PreferenceRegistry.CheckTheme(new Dictionary<string, JsonElement?>(StringComparer.Ordinal)
        {
            ["appearance.mode"] = Json(Quoted("dark")),
            ["appearance.primary"] = Json(Quoted("#ABCDEF")),
            ["appearance.density"] = Json(Quoted("compact")),
            ["typography.scale"] = Json(Quoted("large")),
            ["layout.radius"] = Json(Quoted("round")),
            ["nonsense"] = Json(Quoted("x")),
        });

        check.Accepted.ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark", ["appearance.primary"] = "#abcdef" });
        check.Problems.ShouldBe(new Dictionary<string, string>
        {
            ["appearance.density"] = PreferenceRegistry.NotForThemes,
            ["layout.radius"] = PreferenceRegistry.NotForThemes,
            ["nonsense"] = PreferenceRegistry.UnknownKey,
            ["typography.scale"] = PreferenceRegistry.NotForThemes,
        });
    }

    [Fact]
    public void A_setting_a_theme_may_not_hold_is_refused_even_with_no_value_and_a_bad_value_for_one_it_may_hold_is_refused_as_ever()
    {
        PreferenceRegistry.CheckTheme(new Dictionary<string, JsonElement?> { ["layout.radius"] = null }).Problems.Keys.ShouldBe(["layout.radius"]);
        PreferenceRegistry.CheckTheme(new Dictionary<string, JsonElement?> { ["appearance.mode"] = Json(Quoted("blue")) }).Problems["appearance.mode"].ShouldBe("Use one of: light, dark, system.");
        PreferenceRegistry.CheckTheme(new Dictionary<string, JsonElement?> { ["appearance.mode"] = null }).IsValid.ShouldBeTrue();
        PreferenceRegistry.CheckTheme(new Dictionary<string, JsonElement?>()).Accepted.ShouldBeEmpty();
    }

    // ---- what can be locked -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Every_setting_can_be_locked_except_the_text_size_and_the_effects_level_which_are_accessibility_settings()
    {
        PreferenceRegistry.Definitions.Count(definition => definition.Lockable).ShouldBe(23);
        PreferenceRegistry.Definitions.Where(definition => !definition.Lockable).Select(definition => definition.Key).ShouldBe(["appearance.effects", "typography.scale"]);

        foreach (var key in new[] { "appearance.mode", "appearance.density", "appearance.depth", "navbar.style", "sidebar.state", "layout.radius", "typography.family", "typography.weight" }.Concat(Colours))
        {
            PreferenceRegistry.TryGet(key, out var definition).ShouldBeTrue(key);
            definition!.Lockable.ShouldBeTrue(key);
        }
    }

    [Fact]
    public void A_setting_that_cannot_be_locked_is_still_a_setting_with_a_default_and_words_like_any_other()
    {
        PreferenceRegistry.TryGet("typography.scale", out var scale).ShouldBeTrue();
        PreferenceRegistry.TryGet("appearance.effects", out var effects).ShouldBeTrue();

        scale!.SystemDefault.ShouldBe("default");
        scale.Choices.ShouldBe(["small", "default", "large", "larger"]);
        effects!.SystemDefault.ShouldBe("full");
        effects.Choices.ShouldBe(["full", "reduced", "off"]);
        effects.InThemes.ShouldBeTrue();
    }

    // ---- what applies when nobody has said anything -------------------------------------------------------------------------------

    [Fact]
    public void The_system_defaults_are_exactly_the_twenty_choices_in_key_order()
    {
        PreferenceRegistry.SystemDefaults.Count.ShouldBe(20);
        PreferenceRegistry.SystemDefaults.Keys.ShouldBe(PreferenceRegistry.SystemDefaults.Keys.Order(StringComparer.Ordinal));
        PreferenceRegistry.Definitions.Count.ShouldBe(25);
    }

    [Fact]
    public void The_requirement_of_every_setting_names_what_would_be_valid()
    {
        foreach (var definition in PreferenceRegistry.Definitions)
        {
            definition.Requirement.ShouldBe(definition.Kind == PreferenceKind.Colour ? HexColour.Requirement : $"Use one of: {string.Join(", ", definition.Choices)}.");
        }
    }

    [Fact]
    public void One_colour_spelling_serves_every_place_that_stores_a_colour()
    {
        HexColour.Normalize("#ABCDEF").ShouldBe("#abcdef");
        HexColour.Normalize("#abc").ShouldBeNull();
        HexColour.Normalize(null).ShouldBeNull();
        HexColour.Normalize("").ShouldBeNull();
    }
}
