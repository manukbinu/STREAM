using CompanyERP.Administration.Application.Preferences;

namespace CompanyERP.Administration.Tests.Preferences;

/// <summary>How a set of choices is written to its column and read back: what comes out is always a usable set, whatever is in the column.</summary>
public sealed class StoredPreferencesTests
{
    [Fact]
    public void A_set_is_written_as_a_json_object_in_key_order_and_reads_back_the_same()
    {
        var written = StoredPreferences.Write(new SortedDictionary<string, string>
        {
            ["typography.scale"] = "large",
            ["appearance.mode"] = "dark",
        });

        written.ShouldBe("""{"appearance.mode":"dark","typography.scale":"large"}""");
        StoredPreferences.Read(written).ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark", ["typography.scale"] = "large" });
    }

    [Fact]
    public void The_database_may_spell_the_object_its_own_way_it_still_reads_the_same()
    {
        // jsonb keeps its own formatting: a space after the colon and the comma, and its own key order.
        StoredPreferences.Read("""{"typography.scale": "large", "appearance.mode": "dark"}""")
            .ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark", ["typography.scale"] = "large" });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""["appearance.mode","dark"]""")]
    [InlineData("\"dark\"")]
    [InlineData("42")]
    [InlineData("{ not json")]
    [InlineData("""{"appearance.mode":""")]
    public void Whatever_is_not_an_object_of_choices_reads_as_nothing_chosen(string? stored)
    {
        StoredPreferences.Read(stored).ShouldBeEmpty();
    }

    [Fact]
    public void A_value_that_is_not_text_is_skipped_and_the_rest_is_kept()
    {
        StoredPreferences.Read("""{"appearance.mode":"dark","typography.scale":5,"appearance.density":null,"appearance.effects":{"a":1}}""")
            .ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark" });
    }

    [Fact]
    public void What_is_read_for_the_application_leaves_out_keys_and_values_that_are_no_longer_valid()
    {
        StoredPreferences.ReadValid("""{"appearance.mode":"dark","appearance.density":"cozy","retired":"x","appearance.primary":"#ABCDEF"}""")
            .ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark", ["appearance.primary"] = "#abcdef" });
    }

    [Fact]
    public void Two_sets_are_the_same_when_they_hold_the_same_pairs_in_any_order()
    {
        var left = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" };

        StoredPreferences.AreSame(left, new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" }).ShouldBeTrue();
        StoredPreferences.AreSame(left, new Dictionary<string, string> { ["a"] = "1" }).ShouldBeFalse();
        StoredPreferences.AreSame(left, new Dictionary<string, string> { ["a"] = "1", ["b"] = "3" }).ShouldBeFalse();
        StoredPreferences.AreSame(left, new Dictionary<string, string> { ["a"] = "1", ["c"] = "2" }).ShouldBeFalse();
        StoredPreferences.AreSame(new Dictionary<string, string>(), new Dictionary<string, string>()).ShouldBeTrue();
        StoredPreferences.AreSame(left, new Dictionary<string, string> { ["a"] = "1", ["b"] = "2", ["c"] = "3" }).ShouldBeFalse();
    }

    [Fact]
    public void Values_are_compared_exactly_not_ignoring_case()
    {
        StoredPreferences.AreSame(new Dictionary<string, string> { ["a"] = "dark" }, new Dictionary<string, string> { ["a"] = "Dark" }).ShouldBeFalse();
    }
}
