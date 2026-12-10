using System.Text.Json;
using CompanyERP.Administration.Domain.Preferences;

namespace CompanyERP.Administration.Tests.Preferences;

/// <summary>What a person may keep as a preference: each key, each value that is acceptable and each way a value can be wrong.</summary>
public sealed class PreferenceRegistryTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static PreferenceCheck Check(params (string Key, string? Json)[] entries) =>
        PreferenceRegistry.Check(entries.ToDictionary(entry => entry.Key, entry => entry.Json is null ? (JsonElement?)null : Json(entry.Json), StringComparer.Ordinal));

    private static string Quoted(string value) => JsonSerializer.Serialize(value);

    // --- the keys ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_registry_knows_exactly_these_keys_and_no_others()
    {
        PreferenceRegistry.Definitions.Select(definition => definition.Key).ShouldBe(
        [
            "appearance.accent", "appearance.background", "appearance.density", "appearance.depth", "appearance.effects", "appearance.mode", "appearance.primary",
            "appearance.secondary", "appearance.text", "layout.buttonStyle", "layout.cardStyle", "layout.contentWidth", "layout.fieldStyle", "layout.iconSize",
            "layout.radius", "layout.tableStyle", "navbar.height", "navbar.position", "navbar.style", "sidebar.position", "sidebar.state", "sidebar.style",
            "typography.family", "typography.scale", "typography.weight",
        ]);
    }

    [Fact]
    public void The_constants_are_the_registrys_keys()
    {
        var constants = typeof(PreferenceKeys)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!);

        constants.Order(StringComparer.Ordinal).ShouldBe(PreferenceRegistry.Definitions.Select(definition => definition.Key));
    }

    [Theory]
    [InlineData("appearance.mode", new[] { "light", "dark", "system" })]
    [InlineData("appearance.density", new[] { "comfortable", "compact" })]
    [InlineData("appearance.effects", new[] { "full", "reduced", "off" })]
    [InlineData("typography.scale", new[] { "small", "default", "large", "larger" })]
    public void A_choice_has_exactly_the_words_the_specification_lists(string key, string[] words)
    {
        PreferenceRegistry.TryGet(key, out var definition).ShouldBeTrue();
        definition!.Kind.ShouldBe(PreferenceKind.Choice);
        definition.Choices.ShouldBe(words);
    }

    [Fact]
    public void The_primary_colour_is_a_colour_and_not_a_choice()
    {
        PreferenceRegistry.TryGet("appearance.primary", out var definition).ShouldBeTrue();
        definition!.Kind.ShouldBe(PreferenceKind.Colour);
        definition.Choices.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("appearance.Mode")]
    [InlineData("APPEARANCE.MODE")]
    [InlineData("appearance")]
    [InlineData("appearance.mode ")]
    [InlineData("")]
    [InlineData("theme")]
    public void A_key_is_matched_exactly(string key)
    {
        PreferenceRegistry.TryGet(key, out _).ShouldBeFalse();
    }

    // --- values that are acceptable ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("appearance.mode", "light")]
    [InlineData("appearance.mode", "dark")]
    [InlineData("appearance.mode", "system")]
    [InlineData("appearance.density", "comfortable")]
    [InlineData("appearance.density", "compact")]
    [InlineData("appearance.effects", "full")]
    [InlineData("appearance.effects", "reduced")]
    [InlineData("appearance.effects", "off")]
    [InlineData("typography.scale", "small")]
    [InlineData("typography.scale", "default")]
    [InlineData("typography.scale", "large")]
    [InlineData("typography.scale", "larger")]
    public void Every_word_of_every_choice_is_accepted_as_it_is(string key, string value)
    {
        var check = Check((key, Quoted(value)));

        check.IsValid.ShouldBeTrue();
        check.Accepted.ShouldBe(new Dictionary<string, string> { [key] = value });
    }

    [Theory]
    [InlineData("#1a73e8", "#1a73e8")]
    [InlineData("#1A73E8", "#1a73e8")]
    [InlineData("#ABCDEF", "#abcdef")]
    [InlineData("#AbCdEf", "#abcdef")]
    [InlineData("#000000", "#000000")]
    [InlineData("#FFFFFF", "#ffffff")]
    [InlineData("#0a0B1c", "#0a0b1c")]
    public void A_colour_is_accepted_in_either_case_and_kept_in_lower_case(string sent, string stored)
    {
        var check = Check(("appearance.primary", Quoted(sent)));

        check.IsValid.ShouldBeTrue();
        check.Accepted["appearance.primary"].ShouldBe(stored);
    }

    // --- values that are not ----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("appearance.mode", "blue")]
    [InlineData("appearance.mode", "")]
    [InlineData("appearance.mode", "Dark")]
    [InlineData("appearance.mode", "DARK")]
    [InlineData("appearance.mode", " dark")]
    [InlineData("appearance.mode", "dark ")]
    [InlineData("appearance.mode", "dark\n")]
    [InlineData("appearance.mode", "auto")]
    [InlineData("appearance.density", "cozy")]
    [InlineData("appearance.density", "Compact")]
    [InlineData("appearance.effects", "none")]
    [InlineData("appearance.effects", "on")]
    [InlineData("typography.scale", "huge")]
    [InlineData("typography.scale", "medium")]
    [InlineData("typography.scale", "Default")]
    public void A_word_that_is_not_listed_is_refused_and_the_message_lists_the_words(string key, string value)
    {
        var check = Check((key, Quoted(value)));

        check.IsValid.ShouldBeFalse();
        check.Accepted.ShouldBeEmpty();
        check.Problems.Keys.ShouldBe([key]);
        check.Problems[key].ShouldStartWith("Use one of: ");
        PreferenceRegistry.TryGet(key, out var definition).ShouldBeTrue();
        definition!.Choices.ShouldAllBe(word => check.Problems[key].Contains(word, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("#fff")]
    [InlineData("#FFF")]
    [InlineData("#abc")]
    [InlineData("fff")]
    [InlineData("1a73e8")]
    [InlineData("#1a73e")]
    [InlineData("#1a73e8f")]
    [InlineData("#1a73e8ff")]
    [InlineData("#12345g")]
    [InlineData("#gggggg")]
    [InlineData("##1a73e8")]
    [InlineData("#1a73e8\n")]
    [InlineData("\n#1a73e8")]
    [InlineData(" #1a73e8")]
    [InlineData("#1a73e8 ")]
    [InlineData("#1a 3e8")]
    [InlineData("rgb(26,115,232)")]
    [InlineData("blue")]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#１２３４５６")]
    [InlineData("0x1a73e8")]
    public void A_colour_that_is_not_hash_and_six_hexadecimal_digits_is_refused(string sent)
    {
        var check = Check(("appearance.primary", Quoted(sent)));

        check.IsValid.ShouldBeFalse(sent);
        check.Accepted.ShouldBeEmpty();
        check.Problems["appearance.primary"].ShouldContain("#");
    }

    [Theory]
    [InlineData("5")]
    [InlineData("1.5")]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("{}")]
    [InlineData("""{"a":"dark"}""")]
    [InlineData("[]")]
    [InlineData("""["dark"]""")]
    public void A_value_that_is_not_text_is_refused_for_every_kind_of_key(string json)
    {
        foreach (var key in PreferenceRegistry.Definitions.Select(definition => definition.Key))
        {
            var check = Check((key, json));

            check.IsValid.ShouldBeFalse($"{key}: {json}");
            check.Problems.Keys.ShouldBe([key]);
        }
    }

    // --- null: no explicit value ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_null_is_no_explicit_value_it_is_dropped_and_is_not_a_problem()
    {
        var check = Check(("appearance.mode", Quoted("dark")), ("typography.scale", "null"), ("appearance.density", null));

        check.IsValid.ShouldBeTrue();
        check.Accepted.ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark" });
    }

    [Fact]
    public void A_set_of_nothing_but_nulls_is_a_set_of_nothing()
    {
        var check = Check(("appearance.mode", "null"), ("appearance.primary", "null"));

        check.IsValid.ShouldBeTrue();
        check.Accepted.ShouldBeEmpty();
    }

    [Fact]
    public void An_empty_set_is_valid_and_empty()
    {
        var check = PreferenceRegistry.Check(new Dictionary<string, JsonElement?>());

        check.IsValid.ShouldBeTrue();
        check.Accepted.ShouldBeEmpty();
        check.Problems.ShouldBeEmpty();
    }

    // --- keys that do not exist ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("theme")]
    [InlineData("appearance.colour")]
    [InlineData("Appearance.Mode")]
    [InlineData("appearance.mode.extra")]
    [InlineData("")]
    public void An_unknown_key_is_refused_by_name_as_it_was_sent(string key)
    {
        var check = Check((key, Quoted("dark")));

        check.IsValid.ShouldBeFalse();
        check.Problems.ShouldBe(new Dictionary<string, string> { [key] = PreferenceRegistry.UnknownKey });
    }

    [Fact]
    public void An_unknown_key_is_refused_even_when_its_value_is_null()
    {
        var check = Check(("nonsense", null), ("nonsense-too", "null"));

        check.Problems.Keys.ShouldBe(["nonsense", "nonsense-too"]);
        check.Problems.Values.ShouldAllBe(message => message == PreferenceRegistry.UnknownKey);
    }

    // --- several at once -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Every_bad_entry_is_reported_once_and_the_good_ones_are_still_accepted()
    {
        var check = Check(
            ("appearance.mode", Quoted("blue")),
            ("appearance.density", Quoted("compact")),
            ("appearance.primary", Quoted("#fff")),
            ("unknown.key", Quoted("x")),
            ("typography.scale", "7"));

        check.IsValid.ShouldBeFalse();
        check.Problems.Keys.ShouldBe(["appearance.mode", "appearance.primary", "typography.scale", "unknown.key"]);
        check.Accepted.ShouldBe(new Dictionary<string, string> { ["appearance.density"] = "compact" });
    }

    [Fact]
    public void What_is_accepted_comes_back_in_key_order_whatever_order_it_was_sent_in()
    {
        var check = Check(
            ("typography.scale", Quoted("large")),
            ("appearance.mode", Quoted("dark")),
            ("appearance.primary", Quoted("#ABCDEF")),
            ("appearance.density", Quoted("compact")));

        check.Accepted.Keys.ShouldBe(["appearance.density", "appearance.mode", "appearance.primary", "typography.scale"]);
    }

    [Fact]
    public void The_whole_set_is_valid_with_one_value_of_every_key()
    {
        var check = Check(
            ("appearance.mode", Quoted("system")),
            ("appearance.density", Quoted("comfortable")),
            ("appearance.effects", Quoted("reduced")),
            ("appearance.primary", Quoted("#00AA55")),
            ("typography.scale", Quoted("default")));

        check.IsValid.ShouldBeTrue();
        check.Accepted.Count.ShouldBe(5);
        check.Accepted["appearance.primary"].ShouldBe("#00aa55");
    }

    // --- what was stored before ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_stored_set_keeps_what_is_still_valid_and_drops_what_is_not()
    {
        var kept = PreferenceRegistry.Sanitize(new Dictionary<string, string>
        {
            ["appearance.mode"] = "dark",
            ["appearance.primary"] = "#ABCDEF",
            ["appearance.density"] = "cozy", // a choice that was retired
            ["retired.key"] = "x", // a key that was retired
            ["typography.scale"] = "large",
        });

        kept.ShouldBe(new Dictionary<string, string>
        {
            ["appearance.mode"] = "dark",
            ["appearance.primary"] = "#abcdef",
            ["typography.scale"] = "large",
        });
        kept.Keys.ShouldBe(["appearance.mode", "appearance.primary", "typography.scale"]);
    }

    [Fact]
    public void Every_requirement_tells_a_person_how_to_write_a_valid_value()
    {
        foreach (var definition in PreferenceRegistry.Definitions)
        {
            definition.Requirement.ShouldNotBeNullOrWhiteSpace();
        }

        PreferenceRegistry.TryGet("appearance.primary", out var colour).ShouldBeTrue();
        colour!.Requirement.ShouldContain("#1a73e8");
    }

    [Fact]
    public void The_limit_on_entries_is_far_above_the_keys_there_are()
    {
        // Well beyond the keys (a request of that many is a mistake or abuse, and is told apart from a set of settings), and small enough to refuse before judging them one by one.
        PreferenceRegistry.MaxEntries.ShouldBeGreaterThan(PreferenceRegistry.Definitions.Count * 3);
    }
}
