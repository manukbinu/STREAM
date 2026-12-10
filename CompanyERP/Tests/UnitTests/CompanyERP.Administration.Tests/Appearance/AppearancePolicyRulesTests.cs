using System.Text.Json;
using CompanyERP.Administration.Domain.Preferences;

namespace CompanyERP.Administration.Tests.Appearance;

/// <summary>What the organization may say about a setting, judged the way a person's own choice is, so that what an organization can set is what a person can choose.</summary>
public sealed class AppearancePolicyRulesTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static PolicyInput? Entry(string? valueJson, bool locked = false) => new(valueJson is null ? null : Json(valueJson), locked);

    private static PolicyCheck Check(params (string Key, PolicyInput? Input)[] entries) =>
        AppearancePolicyRules.Check(entries.ToDictionary(entry => entry.Key, entry => entry.Input, StringComparer.Ordinal));

    [Fact]
    public void A_value_a_lock_or_both_are_something_to_say()
    {
        var check = Check(
            ("layout.radius", Entry("\"round\"")),
            ("navbar.style", Entry(null, locked: true)),
            ("appearance.primary", Entry("\"#ABCDEF\"", locked: true)));

        check.IsValid.ShouldBeTrue();
        check.Accepted.ShouldBe(new Dictionary<string, PolicyEntry>
        {
            ["appearance.primary"] = new("#abcdef", true),
            ["layout.radius"] = new("round", false),
            ["navbar.style"] = new(null, true),
        });
        check.Accepted.Keys.ShouldBe(["appearance.primary", "layout.radius", "navbar.style"]);
    }

    [Fact]
    public void Neither_a_value_nor_a_lock_is_nothing_to_say_and_is_not_kept()
    {
        var check = Check(("layout.radius", Entry(null)), ("navbar.style", Entry("null")), ("sidebar.style", null));

        check.IsValid.ShouldBeTrue();
        check.Accepted.ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_setting_is_refused_by_name_whatever_is_said_about_it_and_even_when_nothing_is()
    {
        var check = Check(("nonsense", Entry("\"x\"")), ("Appearance.Mode", Entry("\"dark\"")), ("also.nonsense", null), ("layout.radius", Entry("\"round\"")));

        check.IsValid.ShouldBeFalse();
        check.Problems.ShouldBe(new Dictionary<string, string>
        {
            ["Appearance.Mode"] = PreferenceRegistry.UnknownKey,
            ["also.nonsense"] = PreferenceRegistry.UnknownKey,
            ["nonsense"] = PreferenceRegistry.UnknownKey,
        });
        check.Accepted.Keys.ShouldBe(["layout.radius"]);
    }

    [Theory]
    [InlineData("layout.radius", "\"huge\"", "Use one of: sharp, default, round.")]
    [InlineData("layout.radius", "\"Round\"", "Use one of: sharp, default, round.")]
    [InlineData("layout.radius", "5", "Use one of: sharp, default, round.")]
    [InlineData("layout.radius", "true", "Use one of: sharp, default, round.")]
    [InlineData("layout.radius", "{}", "Use one of: sharp, default, round.")]
    [InlineData("layout.radius", "[\"round\"]", "Use one of: sharp, default, round.")]
    [InlineData("appearance.primary", "\"red\"", "Use a colour written as # and six hexadecimal digits, for example #1a73e8.")]
    [InlineData("appearance.primary", "\"#fff\"", "Use a colour written as # and six hexadecimal digits, for example #1a73e8.")]
    [InlineData("appearance.text", "\"url(javascript:alert(1))\"", "Use a colour written as # and six hexadecimal digits, for example #1a73e8.")]
    public void A_value_the_registry_does_not_accept_is_refused_with_the_words_that_would_be(string key, string valueJson, string message)
    {
        var check = Check((key, Entry(valueJson, locked: true)));

        check.IsValid.ShouldBeFalse();
        check.Problems[key].ShouldBe(message);
        check.Accepted.ShouldBeEmpty("a lock beside a value that is refused is refused with it");
    }

    [Fact]
    public void Every_problem_is_reported_once_and_the_good_entries_are_still_judged()
    {
        var check = Check(
            ("layout.radius", Entry("\"huge\"")),
            ("navbar.style", Entry("\"solid\"", locked: true)),
            ("nonsense", Entry("\"x\"")),
            ("appearance.accent", Entry("\"red\"")));

        check.Problems.Keys.ShouldBe(["appearance.accent", "layout.radius", "nonsense"]);
        check.Accepted.ShouldBe(new Dictionary<string, PolicyEntry> { ["navbar.style"] = new("solid", true) });
    }

    [Fact]
    public void An_empty_policy_is_valid_and_says_nothing()
    {
        var check = AppearancePolicyRules.Check(new Dictionary<string, PolicyInput?>());

        check.IsValid.ShouldBeTrue();
        check.Accepted.ShouldBeEmpty();
    }

    [Fact]
    public void The_five_original_settings_can_be_defaulted_and_the_three_that_are_not_accessibility_settings_locked_too()
    {
        var check = Check(
            ("appearance.mode", Entry("\"light\"", locked: true)),
            ("appearance.density", Entry("\"compact\"", locked: true)),
            ("appearance.effects", Entry("\"reduced\"")),
            ("appearance.primary", Entry("\"#2563EB\"", locked: true)),
            ("typography.scale", Entry("\"large\"")));

        check.IsValid.ShouldBeTrue();
        check.Accepted.Count.ShouldBe(5);
        check.Accepted["appearance.effects"].ShouldBe(new PolicyEntry("reduced", false));
        check.Accepted["typography.scale"].ShouldBe(new PolicyEntry("large", false));
    }

    // ---- the settings that cannot be locked ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("typography.scale", "large")]
    [InlineData("appearance.effects", "off")]
    public void An_accessibility_setting_may_be_given_a_default_because_a_default_is_only_where_a_person_starts(string key, string value)
    {
        var check = Check((key, Entry($"\"{value}\"")));

        check.IsValid.ShouldBeTrue();
        check.NotLockable.ShouldBeEmpty();
        check.Accepted.ShouldBe(new Dictionary<string, PolicyEntry> { [key] = new(value, false) });
    }

    [Theory]
    [InlineData("typography.scale", "\"large\"")]
    [InlineData("typography.scale", null)]
    [InlineData("typography.scale", "null")]
    [InlineData("appearance.effects", "\"off\"")]
    [InlineData("appearance.effects", null)]
    public void An_accessibility_setting_cannot_be_locked_with_a_value_or_without_and_the_message_says_why_and_what_can_still_be_done(string key, string? valueJson)
    {
        var check = Check((key, Entry(valueJson, locked: true)));

        check.IsValid.ShouldBeFalse();
        check.Problems.ShouldBeEmpty("there is nothing wrong with the value: it is the lock that is refused");
        check.NotLockable.ShouldBe(new Dictionary<string, string> { [key] = PreferenceRegistry.NotLockable });
        check.Accepted.ShouldBeEmpty("a default beside a lock that is refused is refused with it");
        PreferenceRegistry.NotLockable.ShouldContain("accessibility");
        PreferenceRegistry.NotLockable.ShouldContain("cannot be locked");
        PreferenceRegistry.NotLockable.ShouldContain("default");
    }

    [Fact]
    public void A_value_that_is_wrong_is_reported_as_wrong_and_not_also_as_a_lock_that_cannot_be_made()
    {
        var check = Check(("typography.scale", Entry("\"huge\"", locked: true)), ("appearance.effects", Entry("5", locked: true)));

        check.Problems.Keys.ShouldBe(["appearance.effects", "typography.scale"]);
        check.NotLockable.ShouldBeEmpty();
    }

    [Fact]
    public void A_lock_that_cannot_be_made_does_not_stop_the_other_entries_from_being_judged_and_every_problem_is_reported_at_once()
    {
        var check = Check(
            ("typography.scale", Entry("\"large\"", locked: true)),
            ("layout.radius", Entry("\"round\"", locked: true)),
            ("appearance.effects", Entry("\"huge\"")),
            ("appearance.mode", Entry("\"dark\"", locked: true)),
            ("nonsense", Entry("\"x\"")));

        check.IsValid.ShouldBeFalse();
        check.NotLockable.Keys.ShouldBe(["typography.scale"]);
        check.Problems.Keys.ShouldBe(["appearance.effects", "nonsense"]);
        check.Accepted.Keys.ShouldBe(["appearance.mode", "layout.radius"], "what is fine is still judged fine; the caller refuses the whole save");
    }

    [Fact]
    public void Every_other_setting_can_be_locked_and_the_two_that_cannot_are_the_text_size_and_the_effects_level()
    {
        foreach (var definition in PreferenceRegistry.Definitions)
        {
            var check = Check((definition.Key, Entry(definition.Kind == PreferenceKind.Colour ? "\"#112233\"" : $"\"{definition.Choices[0]}\"", locked: true)));

            check.IsValid.ShouldBe(definition.Lockable, definition.Key);
        }

        PreferenceRegistry.Definitions.Where(definition => !definition.Lockable).Select(definition => definition.Key).ShouldBe(["appearance.effects", "typography.scale"]);
    }
}
