using CompanyERP.Administration.Domain.Themes;
using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Tests.Themes;

/// <summary>What a theme is called, who it belongs to, and how many a person may keep.</summary>
public sealed class ThemeTests
{
    [Theory]
    [InlineData("Ocean")]
    [InlineData("a")]
    [InlineData("  Night shift (dim)  ")]
    [InlineData("Ünï — 日本語 🎨")]
    public void A_name_of_one_to_sixty_characters_is_fine(string name)
    {
        ThemeRules.NameProblem(name).ShouldBeNull();
    }

    [Fact]
    public void A_name_may_have_sixty_characters_not_sixty_one_and_the_spaces_around_it_do_not_count()
    {
        ThemeRules.NameProblem(new string('a', 60)).ShouldBeNull();
        ThemeRules.NameProblem(" " + new string('a', 60) + " ").ShouldBeNull();
        ThemeRules.NameProblem(new string('a', 61)).ShouldBe("The name can have at most 60 characters.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_theme_needs_a_name(string? name)
    {
        ThemeRules.NameProblem(name).ShouldBe("Enter a name for the theme.");
    }

    [Theory]
    [InlineData("tab\there")]
    [InlineData("new\nline")]
    [InlineData("nul\0")]
    public void A_name_has_no_control_characters(string name)
    {
        ThemeRules.NameProblem(name).ShouldNotBeNull();
    }

    [Fact]
    public void Two_names_that_differ_in_case_or_in_the_spaces_around_them_are_one_name()
    {
        ThemeRules.NormalizeName("Ocean").ShouldBe(ThemeRules.NormalizeName(" ocean "));
        ThemeRules.NormalizeName("Ocean").ShouldNotBe(ThemeRules.NormalizeName("Ocean 2"));
        ThemeRules.NormalizeName("Ocean Blue").ShouldNotBe(ThemeRules.NormalizeName("Ocean  Blue"));
    }

    [Fact]
    public void A_person_keeps_twenty_themes()
    {
        ThemeRules.MaxPersonalThemes.ShouldBe(20);
    }

    [Fact]
    public void A_personal_theme_has_its_person_and_an_organization_theme_has_nobody()
    {
        var mine = Theme.CreatePersonal(42, "  Ocean ", """{"appearance.mode":"dark"}""");
        var ours = Theme.CreateOrganization("Corporate", "{}");

        (mine.Scope, mine.OwnerUserId, mine.Name, mine.NormalizedName, mine.IsPersonal).ShouldBe(("personal", 42L, "Ocean", "OCEAN", true));
        (ours.Scope, ours.OwnerUserId, ours.Name, ours.NormalizedName, ours.IsPersonal).ShouldBe(("organization", null, "Corporate", "CORPORATE", false));
        mine.Settings.ShouldBe("""{"appearance.mode":"dark"}""");
    }

    [Fact]
    public void Saving_over_a_theme_changes_its_name_and_settings_and_never_whose_it_is()
    {
        var theme = Theme.CreatePersonal(42, "Ocean", "{}");

        theme.Update(" Lagoon ", """{"appearance.depth":"strong"}""");

        (theme.Name, theme.NormalizedName, theme.Settings, theme.Scope, theme.OwnerUserId).ShouldBe(("Lagoon", "LAGOON", """{"appearance.depth":"strong"}""", "personal", 42L));
    }

    [Fact]
    public void The_scopes_are_exactly_the_two()
    {
        ThemeScopes.IsKnown("personal").ShouldBeTrue();
        ThemeScopes.IsKnown("organization").ShouldBeTrue();
        ThemeScopes.IsKnown("Personal").ShouldBeFalse();
        ThemeScopes.IsKnown("company").ShouldBeFalse();
        ThemeScopes.IsKnown(null).ShouldBeFalse();
    }

    [Fact]
    public void The_platform_leaves_the_rows_to_the_handler_which_writes_the_one_entry_an_action_makes()
    {
        typeof(Theme).GetCustomAttributes(typeof(NotAuditedAttribute), inherit: true).ShouldNotBeEmpty();
        typeof(Theme).IsAssignableTo(typeof(AuditableEntity)).ShouldBeTrue();
    }
}
