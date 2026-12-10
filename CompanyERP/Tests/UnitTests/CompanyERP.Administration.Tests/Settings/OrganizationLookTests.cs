using CompanyERP.Administration.Application.Settings;
using CompanyERP.Administration.Domain.Themes;

namespace CompanyERP.Administration.Tests.Settings;

/// <summary>Reading the file a new installation takes its look from: what it says is judged by the same rules as what an administrator saves on the screens.</summary>
public sealed class OrganizationLookTests
{
    [Fact]
    public void A_file_gives_the_organization_defaults_and_themes_it_says_tidied_as_the_screens_tidy_them()
    {
        var look = OrganizationLook.Read("""
            {
              "defaults": {
                "appearance.primary": { "value": "#2563EB", "locked": false },
                "layout.tableStyle": { "value": "striped", "locked": true }
              },
              "themes": [ { "name": " Ocean ", "settings": { "appearance.primary": "#2563EB", "appearance.mode": "light" } } ]
            }
            """);

        look.Defaults.Select(setting => (setting.SettingKey, setting.DefaultValue, setting.IsLocked))
            .ShouldBe([("appearance.primary", "#2563eb", false), ("layout.tableStyle", "striped", true)]);
        var theme = look.Themes.ShouldHaveSingleItem();
        theme.Name.ShouldBe("Ocean");
        theme.Scope.ShouldBe(ThemeScopes.Organization);
        theme.OwnerUserId.ShouldBeNull();
        theme.Settings.ShouldBe("""{"appearance.mode":"light","appearance.primary":"#2563eb"}""");
    }

    [Theory]
    [InlineData("""{ "defaults": { "nonsense.key": { "value": "x", "locked": false } } }""", "nonsense.key")]
    [InlineData("""{ "defaults": { "layout.tableStyle": { "value": "polka", "locked": false } } }""", "layout.tableStyle")]
    [InlineData("""{ "defaults": { "typography.scale": { "value": "large", "locked": true } } }""", "typography.scale")]
    [InlineData("""{ "themes": [ { "name": "Tall", "settings": { "navbar.height": "tall" } } ] }""", "navbar.height")]
    [InlineData("""{ "themes": [ { "name": "", "settings": {} } ] }""", "name")]
    [InlineData("""{ "themes": [ { "name": "Ocean" }, { "name": "ocean " } ] }""", "two themes")]
    [InlineData("this is not json", "JSON")]
    [InlineData("null", "empty")]
    public void A_file_that_says_something_the_application_would_refuse_is_refused_whole_and_says_what(string json, string what)
    {
        var refusal = Should.Throw<InvalidDataException>(() => OrganizationLook.Read(json));

        refusal.Message.ShouldContain(what);
    }

    [Fact]
    public void A_file_that_says_nothing_gives_nothing()
    {
        var look = OrganizationLook.Read("{}");

        look.Defaults.ShouldBeEmpty();
        look.Themes.ShouldBeEmpty();
    }
}
