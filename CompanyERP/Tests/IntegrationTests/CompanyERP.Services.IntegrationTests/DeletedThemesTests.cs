using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Deleted themes: <c>GET /api/v1/settings/themes/deleted</c>, one of them in full, and <c>POST .../{id}/restore</c>. Whoever could delete a theme can see it among the deleted ones
/// and bring it back, and nobody else; a name that has been taken and the limit of twenty still hold.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class DeletedThemesTests(PlatformFixture platform)
{
    private const string Url = SettingsKit.ThemesUrl;

    private static string Path(long id) => $"{Url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static string DeletedPath(long id) => $"{Url}/deleted/{id.ToString(CultureInfo.InvariantCulture)}";

    private static string RestorePath(long id) => $"{Path(id)}/restore";

    private static string Body(string name, string? scope = null) =>
        $"{{\"name\":{JsonSerializer.Serialize(name)},\"values\":{{\"appearance.mode\":\"dark\",\"appearance.primary\":\"#112233\"}}{(scope is null ? string.Empty : $",\"scope\":\"{scope}\"")}}}";

    private static string UniqueName() => $"Gone {Guid.NewGuid():N}"[..13];

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
            return await response.ReadJsonAsync();
        }
    }

    private static async Task<JsonElement> CreateAsync(AdminPerson person, string name, string? scope = null) =>
        await OkAsync(await person.PostAsync(Url, Body(name, scope)), HttpStatusCode.Created);

    private static async Task DeleteAsync(AdminPerson person, long id)
    {
        using var response = await person.DeleteAsync(Path(id));
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<long[]> DeletedIdsAsync(AdminPerson person, string search) =>
        [.. (await OkAsync(await person.GetAsync($"{Url}/deleted?search={Uri.EscapeDataString(search)}"))).GetProperty("items").EnumerateArray().Select(theme => theme.Id())];

    [Theory]
    [InlineData("GET", "/deleted")]
    [InlineData("GET", "/deleted/1")]
    [InlineData("POST", "/1/restore")]
    public async Task Without_signing_in_each_is_a_401(string verb, string suffix)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(verb), Url + suffix);

        using var response = await client.SendAsync(request, Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task A_persons_deleted_theme_is_listed_read_in_full_and_brought_back_as_it_was_and_asking_twice_is_not_an_error()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var name = UniqueName();
        var theme = await CreateAsync(person, name);

        (await DeletedIdsAsync(person, name)).ShouldBeEmpty("it is not deleted yet");
        await DeleteAsync(person, theme.Id());

        var listed = (await OkAsync(await person.GetAsync($"{Url}/deleted?search={Uri.EscapeDataString(name.ToUpperInvariant())}"))).GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        listed.PropertyNames().ShouldBe(["id", "name", "scope", "isDeleted"]);
        listed.Id().ShouldBe(theme.Id());

        var detail = await OkAsync(await person.GetAsync(DeletedPath(theme.Id())));
        detail.Flag("isDeleted").ShouldBeTrue();
        detail.GetProperty("name").GetString().ShouldBe(name);
        detail.GetProperty("values").GetProperty("appearance.primary").GetString().ShouldBe("#112233");

        var restored = await OkAsync(await person.PostAsync(RestorePath(theme.Id()), "{}"));
        restored.GetProperty("name").GetString().ShouldBe(name);
        SettingsKit.Map(restored.GetProperty("values")).ShouldBe(SettingsKit.Map(theme.GetProperty("values")));

        (await OkAsync(await person.GetAsync(Path(theme.Id())))).Id().ShouldBe(theme.Id());
        (await DeletedIdsAsync(person, name)).ShouldBeEmpty();
        using var read = await person.GetAsync(DeletedPath(theme.Id()));
        await read.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");

        var again = await OkAsync(await person.PostAsync(RestorePath(theme.Id()), "{}"));
        again.GetRawText().ShouldBe(restored.GetRawText(), "nothing changes the second time");
    }

    [Fact]
    public async Task The_deleted_themes_can_be_read_with_the_one_deleted_last_first()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var token = $"Gone {Guid.NewGuid():N}"[..13];
        var bravo = await CreateAsync(person, $"{token} Bravo");
        var alpha = await CreateAsync(person, $"{token} Alpha");
        var charlie = await CreateAsync(person, $"{token} Charlie");
        foreach (var theme in new[] { bravo, charlie, alpha })
        {
            await DeleteAsync(person, theme.Id());
        }

        async Task<long[]> IdsAsync(string order) =>
            [.. (await OkAsync(await person.GetAsync($"{Url}/deleted?search={Uri.EscapeDataString(token)}&{order}"))).GetProperty("items").EnumerateArray().Select(theme => theme.Id())];

        (await IdsAsync("sortBy=deletedAt&sortDirection=desc")).ShouldBe([alpha.Id(), charlie.Id(), bravo.Id()]);
        (await IdsAsync("sortBy=deletedAt&sortDirection=asc")).ShouldBe([bravo.Id(), charlie.Id(), alpha.Id()]);
        (await IdsAsync(string.Empty)).ShouldBe([alpha.Id(), bravo.Id(), charlie.Id()], "without a sort, by name, as it was");
    }

    [Fact]
    public async Task Restoring_is_one_entry_in_the_activity_log_that_names_the_theme()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var name = UniqueName();
        var theme = await CreateAsync(person, name);
        await DeleteAsync(person, theme.Id());

        var entries = await ActivityWatch.DuringAsync(platform, async () => await OkAsync(await person.PostAsync(RestorePath(theme.Id()), "{}")));

        var entry = entries.Where(seen => seen.UserId == person.UserId).ShouldHaveSingleItem();
        (entry.Type, entry.Module, entry.Section, entry.Entity, entry.RecordId).ShouldBe(
            (ActivityTypes.Restore, "Settings", "Appearance", "Theme", theme.Id().ToString(CultureInfo.InvariantCulture)));
        entry.Description.ShouldBe($"Restored Theme '{name}'");
        entry.Label("record").ShouldBe(name);
    }

    [Fact]
    public async Task Nobody_sees_or_restores_another_persons_deleted_theme()
    {
        var ada = await SettingsKit.EveryoneAsync(platform);
        var grace = await SettingsKit.AdministratorAsync(platform);
        var name = UniqueName();
        var theme = await CreateAsync(ada, name);
        await DeleteAsync(ada, theme.Id());

        (await DeletedIdsAsync(grace, name)).ShouldBeEmpty("not even a person who may change the organization's defaults");
        using var read = await grace.GetAsync(DeletedPath(theme.Id()));
        using var restore = await grace.PostAsync(RestorePath(theme.Id()), "{}");

        await read.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
        await restore.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
        (await DeletedIdsAsync(ada, name)).ShouldBe([theme.Id()], "and it is still deleted");
    }

    [Fact]
    public async Task A_deleted_organization_theme_is_for_the_people_who_may_change_the_organizations_defaults()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var other = await SettingsKit.AdministratorAsync(platform);
        var everyone = await SettingsKit.EveryoneAsync(platform);
        var name = UniqueName();
        var theme = await CreateAsync(administrator, name, "organization");

        try
        {
            await DeleteAsync(administrator, theme.Id());

            (await DeletedIdsAsync(everyone, name)).ShouldBeEmpty();
            using var read = await everyone.GetAsync(DeletedPath(theme.Id()));
            await read.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
            using var refused = await everyone.PostAsync(RestorePath(theme.Id()), "{}");
            await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");

            (await DeletedIdsAsync(other, name)).ShouldBe([theme.Id()]);
            var restored = await OkAsync(await other.PostAsync(RestorePath(theme.Id()), "{}"));
            restored.GetProperty("scope").GetString().ShouldBe("organization");
            (await OkAsync(await everyone.GetAsync(Path(theme.Id())))).Id().ShouldBe(theme.Id());
        }
        finally
        {
            await SettingsKit.ForgetThemesAsync(theme.Id());
        }
    }

    [Fact]
    public async Task A_theme_whose_name_has_been_taken_since_stays_deleted_until_the_name_is_free()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var name = UniqueName();
        var old = await CreateAsync(person, name);
        await DeleteAsync(person, old.Id());
        var successor = await CreateAsync(person, name.ToUpperInvariant());

        using var refused = await person.PostAsync(RestorePath(old.Id()), "{}");
        await refused.ProblemAsync(HttpStatusCode.Conflict, "theme.name_taken");

        await DeleteAsync(person, successor.Id());
        (await OkAsync(await person.PostAsync(RestorePath(old.Id()), "{}"))).Id().ShouldBe(old.Id());
    }

    [Fact]
    public async Task A_person_who_already_keeps_twenty_themes_cannot_bring_another_back()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var old = await CreateAsync(person, UniqueName());
        await DeleteAsync(person, old.Id());

        for (var made = 0; made < 20; made++)
        {
            await CreateAsync(person, $"Kept {made}");
        }

        using var refused = await person.PostAsync(RestorePath(old.Id()), "{}");

        await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "theme.limit_reached");
    }
}
