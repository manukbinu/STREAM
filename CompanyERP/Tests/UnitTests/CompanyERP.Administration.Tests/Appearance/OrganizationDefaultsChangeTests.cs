using CompanyERP.Administration.Application.Appearance;
using CompanyERP.Administration.Domain.Preferences;

namespace CompanyERP.Administration.Tests.Appearance;

/// <summary>What changed between two states of the organization's defaults, and the sentence the activity log says about it.</summary>
public sealed class OrganizationDefaultsChangeTests
{
    private static Dictionary<string, PolicyEntry> State(params (string Key, string? Value, bool Locked)[] entries) =>
        entries.ToDictionary(entry => entry.Key, entry => new PolicyEntry(entry.Value, entry.Locked), StringComparer.Ordinal);

    [Fact]
    public void The_same_state_is_no_change()
    {
        var state = State(("layout.radius", "round", true), ("navbar.style", null, true));

        var change = OrganizationDefaultsChange.Between(state, State(("navbar.style", null, true), ("layout.radius", "round", true)));

        change.IsEmpty.ShouldBeTrue();
        change.Old.ShouldBeEmpty();
        change.New.ShouldBeEmpty();
    }

    [Fact]
    public void Nothing_to_nothing_is_no_change()
    {
        OrganizationDefaultsChange.Between(State(), State()).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_default_set_for_the_first_time_has_nothing_before_it()
    {
        var change = OrganizationDefaultsChange.Between(State(), State(("layout.radius", "round", false)));

        change.IsEmpty.ShouldBeFalse();
        change.Old.ShouldBe(new Dictionary<string, PolicyView?> { ["layout.radius"] = null });
        change.New.ShouldBe(new Dictionary<string, PolicyView?> { ["layout.radius"] = new("round", false) });
        change.Description.ShouldBe("Changed the organization defaults: layout.radius (default round)");
    }

    [Fact]
    public void A_lock_added_and_a_lock_lifted_and_a_default_changed_are_each_a_change_of_that_setting_only()
    {
        var before = State(("layout.radius", "round", false), ("navbar.style", "solid", true), ("sidebar.style", "solid", false), ("appearance.mode", "dark", true));
        var after = State(("layout.radius", "round", true), ("navbar.style", "solid", false), ("sidebar.style", "glass", false), ("appearance.mode", "dark", true));

        var change = OrganizationDefaultsChange.Between(before, after);

        change.New.Keys.ShouldBe(["layout.radius", "navbar.style", "sidebar.style"]);
        change.Old["layout.radius"].ShouldBe(new PolicyView("round", false));
        change.New["layout.radius"].ShouldBe(new PolicyView("round", true));
        change.Old["navbar.style"].ShouldBe(new PolicyView("solid", true));
        change.New["navbar.style"].ShouldBe(new PolicyView("solid", false));
        change.Old["sidebar.style"].ShouldBe(new PolicyView("solid", false));
        change.New["sidebar.style"].ShouldBe(new PolicyView("glass", false));
        change.Description.ShouldBe("Changed the organization defaults: layout.radius (default round, locked), navbar.style (default solid), sidebar.style (default glass)");
    }

    [Fact]
    public void A_setting_the_organization_stops_saying_anything_about_is_no_longer_set()
    {
        var change = OrganizationDefaultsChange.Between(State(("layout.radius", "round", true)), State());

        change.Old["layout.radius"].ShouldBe(new PolicyView("round", true));
        change.New["layout.radius"].ShouldBeNull();
        change.Description.ShouldBe("Changed the organization defaults: layout.radius (no longer set)");
    }

    [Fact]
    public void A_lock_with_no_value_reads_as_locked()
    {
        OrganizationDefaultsChange.Between(State(), State(("navbar.style", null, true))).Description
            .ShouldBe("Changed the organization defaults: navbar.style (locked)");
    }

    [Fact]
    public void A_long_list_is_named_up_to_ten_settings_and_then_counted_so_the_sentence_stays_short()
    {
        var after = PreferenceRegistry.Definitions.Where(definition => definition.Kind == PreferenceKind.Choice).Select(definition => (definition.Key, (string?)definition.Choices[0], false)).ToArray();

        var change = OrganizationDefaultsChange.Between(State(), State(after));

        change.New.Count.ShouldBe(20);
        change.Description.ShouldEndWith("and 10 more");
        change.Description.Length.ShouldBeLessThan(900, "the activity log accepts a description of at most 1000 characters");
    }

    [Fact]
    public void Old_and_new_list_the_settings_in_key_order()
    {
        var change = OrganizationDefaultsChange.Between(State(), State(("typography.scale", "large", false), ("appearance.mode", "dark", false), ("layout.radius", "round", false)));

        change.Old.Keys.ShouldBe(["appearance.mode", "layout.radius", "typography.scale"]);
        change.New.Keys.ShouldBe(["appearance.mode", "layout.radius", "typography.scale"]);
    }
}
