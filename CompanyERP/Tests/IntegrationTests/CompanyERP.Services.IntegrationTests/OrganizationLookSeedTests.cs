using CompanyERP.Administration.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The look a new installation starts with (docs/adr/0037), on the real database: the seed adds the organization's defaults and themes of the seed file where there are none, a new
/// person sees them, and it never takes a choice away. The organization's look is one for the whole test database, so each test starts from none and leaves none (the tests of
/// this collection run one at a time).
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class OrganizationLookSeedTests(PlatformFixture platform)
{
    private static async Task ForgetTheLookAsync()
    {
        await AdminDb.ExecuteAsync("DELETE FROM administration.appearance_policies");
        await SettingsKit.ForgetOrganizationThemesAsync();
    }

    private Task<(int Defaults, int Themes)> SeedAsync() =>
        AdministrationDatabase.SeedOrganizationLookAsync(platform.Administration.Services, NullLogger.Instance, Ct);

    [Fact]
    public void The_seed_file_that_ships_is_one_the_application_accepts()
    {
        var look = AdministrationDatabase.ReadOrganizationLook();

        look.Defaults.ShouldNotBeEmpty();
        look.Themes.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_new_installation_has_the_organization_defaults_and_themes_of_the_file_and_a_new_person_sees_them()
    {
        await ForgetTheLookAsync();
        try
        {
            var look = AdministrationDatabase.ReadOrganizationLook();

            var added = await SeedAsync();

            added.ShouldBe((look.Defaults.Count, look.Themes.Count));

            // A new person, who has chosen nothing, is shown what the organization says...
            var person = await SettingsKit.EveryoneAsync(platform);
            using var appearance = await person.GetAsync(SettingsKit.AppearanceUrl);
            appearance.StatusCode.ShouldBe(HttpStatusCode.OK, await appearance.Content.ReadAsStringAsync(Ct));
            var body = await appearance.ReadJsonAsync();
            SettingsKit.Map(body.GetProperty("own")).ShouldBeEmpty();
            var shown = SettingsKit.Map(body.GetProperty("values"));
            foreach (var setting in look.Defaults.Where(setting => setting.DefaultValue is not null))
            {
                shown[setting.SettingKey].ShouldBe(setting.DefaultValue, setting.SettingKey);
            }

            // ... and is offered the organization's themes.
            using var themes = await person.GetAsync(SettingsKit.ThemesUrl);
            themes.StatusCode.ShouldBe(HttpStatusCode.OK);
            var offered = (await themes.ReadJsonAsync()).EnumerateArray().Where(theme => theme.Text("scope") == "organization").Select(theme => theme.Text("name")).ToList();
            offered.ShouldBe(look.Themes.Select(theme => theme.Name), ignoreOrder: true);
        }
        finally
        {
            await ForgetTheLookAsync();
        }
    }

    [Fact]
    public async Task It_is_safe_to_run_again_and_finds_nothing_the_second_time()
    {
        await ForgetTheLookAsync();
        try
        {
            await SeedAsync();

            (await SeedAsync()).ShouldBe((0, 0));
        }
        finally
        {
            await ForgetTheLookAsync();
        }
    }

    [Fact]
    public async Task It_never_takes_an_administrators_choice_away()
    {
        await ForgetTheLookAsync();
        try
        {
            var administrator = await SettingsKit.AdministratorAsync(platform);
            using var chosen = await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("appearance.primary", "#112233", false)));
            chosen.StatusCode.ShouldBe(HttpStatusCode.OK, await chosen.Content.ReadAsStringAsync(Ct));

            var added = await SeedAsync();

            added.Defaults.ShouldBe(0, "the organization has said something about the look, so the seed says nothing about it");
            using var after = await administrator.GetAsync(SettingsKit.DefaultsUrl);
            var settings = (await after.ReadJsonAsync()).GetProperty("settings");
            settings.EnumerateObject().Select(setting => setting.Name).ShouldBe(["appearance.primary"]);
            settings.GetProperty("appearance.primary").GetProperty("value").GetString().ShouldBe("#112233");
        }
        finally
        {
            await ForgetTheLookAsync();
        }
    }

    [Fact]
    public async Task It_does_not_bring_back_what_somebody_deleted()
    {
        await ForgetTheLookAsync();
        try
        {
            await SeedAsync();
            // As the screens delete: the rows stay, marked deleted.
            await AdminDb.ExecuteAsync("UPDATE administration.themes SET is_deleted = true, deleted_at = now(), deleted_by = 1 WHERE scope = 'organization'");
            await AdminDb.ExecuteAsync("UPDATE administration.appearance_policies SET is_deleted = true, deleted_at = now(), deleted_by = 1");

            (await SeedAsync()).ShouldBe((0, 0));
        }
        finally
        {
            await ForgetTheLookAsync();
        }
    }
}
