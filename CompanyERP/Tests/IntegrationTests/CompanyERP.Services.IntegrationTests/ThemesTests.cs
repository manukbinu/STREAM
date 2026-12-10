using System.Globalization;
using System.Text;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>/api/v1/settings/themes</c>: a person's own themes and the organization's. Whose they are, what a name and a set of settings may be, the limit of twenty, a stale save, and what only
/// a person who may change the organization's defaults can do. Through real HTTP and the real database; every person here is new, so nothing they make is anyone else's, and the
/// organization's themes (shared by the whole test database) are taken away by the test that made them.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ThemesTests(PlatformFixture platform)
{
    private const string Url = SettingsKit.ThemesUrl;

    private static string Theme(string name, string valuesJson = """{"appearance.mode":"dark"}""", string? scope = null, uint? version = null) =>
        "{" + $"\"name\":{JsonSerializer.Serialize(name)},\"values\":{valuesJson}"
        + (scope is null ? string.Empty : $",\"scope\":\"{scope}\"")
        + (version is null ? string.Empty : $",\"version\":{version.Value.ToString(CultureInfo.InvariantCulture)}")
        + "}";

    private static string Path(long id) => $"{Url}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
            return await response.ReadJsonAsync();
        }
    }

    private static async Task<JsonElement> CreateAsync(AdminPerson person, string name, string valuesJson = """{"appearance.mode":"dark"}""", string? scope = null) =>
        await OkAsync(await person.PostAsync(Url, Theme(name, valuesJson, scope)), HttpStatusCode.Created);

    private static string UniqueName(string prefix = "Theme") => $"{prefix} {Guid.NewGuid():N}"[..(prefix.Length + 9)];

    private static async Task<JsonElement> ListAsync(AdminPerson person) => await OkAsync(await person.GetAsync(Url));

    private static long[] IdsOf(JsonElement list) => [.. list.EnumerateArray().Select(theme => theme.GetProperty("id").GetInt64())];

    // ---- who may ask --------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/1")]
    [InlineData("POST", "")]
    [InlineData("PUT", "/1")]
    [InlineData("DELETE", "/1")]
    public async Task Without_signing_in_every_verb_is_a_401(string verb, string suffix)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(verb), Url + suffix);
        if (verb is "POST" or "PUT")
        {
            request.Content = new StringContent(Theme("Ocean"), Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task While_a_password_change_is_still_required_nothing_is_allowed()
    {
        var person = (await SettingsKit.EveryoneAsync(platform)).MustChangePassword();

        using var read = await person.GetAsync(Url);
        using var write = await person.PostAsync(Url, Theme("Ocean"));

        await read.ProblemAsync(HttpStatusCode.Forbidden, "auth.password_change_required");
        await write.ProblemAsync(HttpStatusCode.Forbidden, "auth.password_change_required");
    }

    [Fact]
    public async Task Any_signed_in_person_keeps_their_own_themes_with_no_permission_at_all()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        var theme = await CreateAsync(person, UniqueName());

        theme.GetProperty("scope").GetString().ShouldBe("personal");
    }

    // ---- making and reading ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_theme_is_201_with_where_to_find_it_and_in_the_agreed_shape_with_the_values_as_the_registry_wrote_them()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var name = UniqueName("Ocean");

        using var response = await person.PostAsync(Url, Theme($"  {name}  ", """{"appearance.mode":"dark","appearance.primary":"#ABCDEF","appearance.depth":"strong","appearance.effects":"reduced"}"""));

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var theme = await response.ReadJsonAsync();
        theme.PropertyNames().ShouldBe(["id", "name", "scope", "values", "version"]);
        theme.GetProperty("name").GetString().ShouldBe(name, "without the spaces around it");
        theme.GetProperty("scope").GetString().ShouldBe("personal");
        SettingsKit.Map(theme.GetProperty("values")).ShouldBe(
            new Dictionary<string, string> { ["appearance.depth"] = "strong", ["appearance.effects"] = "reduced", ["appearance.mode"] = "dark", ["appearance.primary"] = "#abcdef" });
        theme.GetProperty("version").GetUInt32().ShouldBeGreaterThan(0u);
        response.Headers.Location!.ToString().ShouldEndWith($"{Url}/{theme.GetProperty("id").GetInt64()}");

        var read = await OkAsync(await person.GetAsync(Path(theme.GetProperty("id").GetInt64())));
        read.GetRawText().ShouldBe(theme.GetRawText());
    }

    [Fact]
    public async Task The_row_is_the_persons_and_is_stamped_by_the_platform()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        var theme = await CreateAsync(person, UniqueName());

        var row = (await AdminDb.RowsAsync("SELECT scope, owner_user_id, created_by, is_deleted::text FROM administration.themes WHERE id = @id", ("id", theme.Id())))[0];
        row.ShouldBe(["personal", person.UserId.ToString(CultureInfo.InvariantCulture), person.UserId.ToString(CultureInfo.InvariantCulture), "false"]);
    }

    [Fact]
    public async Task A_theme_with_no_settings_is_a_theme_and_so_is_one_that_leaves_values_null_inside()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        var empty = await CreateAsync(person, UniqueName(), "{}");
        var nulls = await CreateAsync(person, UniqueName(), """{"appearance.mode":null,"appearance.accent":"#112233"}""");

        empty.GetProperty("values").EnumerateObject().ShouldBeEmpty();
        SettingsKit.Map(nulls.GetProperty("values")).ShouldBe(new Dictionary<string, string> { ["appearance.accent"] = "#112233" });
    }

    [Fact]
    public async Task The_list_is_the_persons_own_by_name_and_then_the_organizations_and_never_anybody_elses()
    {
        var ada = await SettingsKit.EveryoneAsync(platform);
        var grace = await SettingsKit.EveryoneAsync(platform);
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var adas = new[] { await CreateAsync(ada, "Zeta " + Guid.NewGuid().ToString("N")[..6]), await CreateAsync(ada, "alpha " + Guid.NewGuid().ToString("N")[..6]) };
        var graces = await CreateAsync(grace, UniqueName());
        var organization = await CreateAsync(administrator, UniqueName("Corporate"), scope: "organization");

        try
        {
            var seenByAda = await ListAsync(ada);

            var mine = seenByAda.EnumerateArray().Where(theme => theme.GetProperty("scope").GetString() == "personal").Select(theme => theme.GetProperty("name").GetString()!).ToArray();
            mine.ShouldBe([adas[1].GetProperty("name").GetString()!, adas[0].GetProperty("name").GetString()!], "her own, by name whatever the case");
            IdsOf(seenByAda).ShouldContain(organization.Id());
            IdsOf(seenByAda).ShouldNotContain(graces.Id());

            var scopes = seenByAda.EnumerateArray().Select(theme => theme.GetProperty("scope").GetString()).ToList();
            scopes.IndexOf("organization").ShouldBeGreaterThan(scopes.LastIndexOf("personal"), "the person's own come first");
            seenByAda.EnumerateArray().ShouldAllBe(theme => theme.GetProperty("scope").GetString() == "organization" || theme.GetProperty("id").GetInt64() != graces.Id());
        }
        finally
        {
            await SettingsKit.ForgetThemesAsync(organization.Id());
        }
    }

    [Fact]
    public async Task A_person_with_no_themes_of_their_own_gets_a_list_that_has_none_of_them()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        var list = await ListAsync(person);

        list.ValueKind.ShouldBe(JsonValueKind.Array);
        list.EnumerateArray().ShouldAllBe(theme => theme.GetProperty("scope").GetString() == "organization");
    }

    // ---- the name -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_name_is_one_name_whatever_its_case_for_one_person_and_a_different_person_may_use_it()
    {
        var ada = await SettingsKit.EveryoneAsync(platform);
        var grace = await SettingsKit.EveryoneAsync(platform);
        var name = UniqueName("Ocean");
        await CreateAsync(ada, name);

        using var again = await ada.PostAsync(Url, Theme(name.ToUpperInvariant()));
        using var spaced = await ada.PostAsync(Url, Theme($"  {name.ToLowerInvariant()} "));
        var problem = await again.ProblemAsync(HttpStatusCode.Conflict, "theme.name_taken");
        await spaced.ProblemAsync(HttpStatusCode.Conflict, "theme.name_taken");

        problem.FieldsOf().ShouldBe(["name"]);
        problem.FieldErrors("name").ShouldBe(["You already have a theme with this name. Choose a different one."]);
        await CreateAsync(grace, name);
    }

    [Fact]
    public async Task A_deleted_themes_name_can_be_used_again()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var name = UniqueName();
        var first = await CreateAsync(person, name);

        (await person.DeleteAsync(Path(first.Id()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var second = await CreateAsync(person, name);
        second.Id().ShouldNotBe(first.Id());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_theme_needs_a_name(string name)
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = await person.PostAsync(Url, Theme(name));

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("name").ShouldBe(["Enter a name for the theme."]);
    }

    [Fact]
    public async Task A_name_may_have_sixty_characters_and_not_sixty_one()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var sixty = new string('a', 59) + Guid.NewGuid().ToString("N")[0];

        (await CreateAsync(person, sixty)).GetProperty("name").GetString()!.Length.ShouldBe(60);

        using var tooLong = await person.PostAsync(Url, Theme(sixty + "b"));
        (await tooLong.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("name").ShouldBe(["The name can have at most 60 characters."]);
    }

    [Fact]
    public async Task A_name_with_a_control_character_or_a_missing_name_is_refused_with_the_form_in_the_standard_shape()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var control = await person.PostAsync(Url, Theme("tab\there"));
        using var missing = await person.PostAsync(Url, """{"values":{}}""");

        (await control.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["name"]);
        (await missing.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["name"]);
    }

    // ---- the settings -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_theme_holds_the_colours_the_mode_the_depth_and_the_effects_level_and_a_setting_it_may_not_hold_is_refused_by_name()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = await person.PostAsync(
            Url,
            Theme(UniqueName(), """{"appearance.mode":"dark","appearance.density":"compact","typography.scale":"large","layout.radius":"round","navbar.style":"solid","nonsense":"x"}"""));

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldsOf().ShouldBe(["values.appearance.density", "values.layout.radius", "values.navbar.style", "values.nonsense", "values.typography.scale"]);
        problem.FieldErrors("values.appearance.density").ShouldBe(["A theme can hold colours, the mode, the depth and the effects level only."]);
        problem.FieldErrors("values.nonsense").ShouldBe(["This setting does not exist."]);
    }

    [Theory]
    [InlineData("appearance.mode", "\"blue\"", "Use one of: light, dark, system.")]
    [InlineData("appearance.depth", "\"deep\"", "Use one of: subtle, default, strong.")]
    [InlineData("appearance.effects", "5", "Use one of: full, reduced, off.")]
    [InlineData("appearance.primary", "\"red\"", "Use a colour written as # and six hexadecimal digits, for example #1a73e8.")]
    [InlineData("appearance.text", "\"url(javascript:alert(1))\"", "Use a colour written as # and six hexadecimal digits, for example #1a73e8.")]
    [InlineData("appearance.background", "true", "Use a colour written as # and six hexadecimal digits, for example #1a73e8.")]
    public async Task A_value_the_registry_does_not_accept_is_refused_with_the_words_that_would_be(string key, string valueJson, string message)
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = await person.PostAsync(Url, Theme(UniqueName(), "{" + JsonSerializer.Serialize(key) + ":" + valueJson + "}"));

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors($"values.{key}").ShouldBe([message]);
    }

    [Theory]
    [InlineData("""{"name":"Ocean"}""", "values")]
    [InlineData("""{"name":"Ocean","values":null}""", "values")]
    public async Task A_theme_that_sends_no_settings_at_all_is_refused_and_says_so(string body, string field)
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = await person.PostAsync(Url, body);

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe([field]);
    }

    [Theory]
    [InlineData("""{"name":"Ocean","values":[]}""")]
    [InlineData("""{"name":"Ocean","values":"dark"}""")]
    [InlineData("[1,2]")]
    [InlineData("not json at all")]
    [InlineData("")]
    public async Task A_body_that_is_not_the_agreed_shape_is_a_400_in_the_standard_form_with_nothing_of_the_framework_in_it(string body)
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = await person.PostAsync(Url, body);

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).GetProperty("errors").EnumerateObject().ShouldNotBeEmpty();
    }

    [Fact]
    public async Task More_settings_than_could_be_meant_are_refused_without_listing_them_all()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var many = string.Join(',', Enumerable.Range(0, 101).Select(number => $"\"key{number}\":\"x\""));

        using var response = await person.PostAsync(Url, Theme(UniqueName(), "{" + many + "}"));

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["values"]);
    }

    [Fact]
    public async Task Who_a_theme_is_for_is_personal_unless_it_says_organization_and_nothing_else_is_a_scope()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = await person.PostAsync(Url, Theme(UniqueName(), "{}", scope: "company"));

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["scope"]);
        (await CreateAsync(person, UniqueName(), "{}", scope: "personal")).GetProperty("scope").GetString().ShouldBe("personal");
    }

    // ---- twenty ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_keeps_twenty_themes_and_the_twenty_first_is_refused_until_one_is_deleted_without_touching_anybody_else()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var other = await SettingsKit.EveryoneAsync(platform);
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var ids = new List<long>();
        long? organizationId = null;

        try
        {
            for (var number = 0; number < 20; number++)
            {
                ids.Add((await CreateAsync(person, UniqueName())).Id());
            }

            using var refused = await person.PostAsync(Url, Theme(UniqueName()));
            var problem = await refused.ProblemAsync(HttpStatusCode.UnprocessableEntity, "theme.limit_reached");
            problem.GetProperty("detail").GetString().ShouldBe("You can keep at most 20 themes of your own. Delete one to save another.");

            // The organization's themes are not a person's: they are not counted, and another person has twenty of their own to keep.
            organizationId = (await CreateAsync(administrator, UniqueName("Corporate"), scope: "organization")).Id();
            await CreateAsync(other, UniqueName());

            (await person.DeleteAsync(Path(ids[0]))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            await CreateAsync(person, UniqueName());

            using var again = await person.PostAsync(Url, Theme(UniqueName()));
            await again.ProblemAsync(HttpStatusCode.UnprocessableEntity, "theme.limit_reached");
        }
        finally
        {
            if (organizationId is { } id)
            {
                await SettingsKit.ForgetThemesAsync(id);
            }
        }
    }

    // ---- changing ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Saving_the_form_over_a_theme_replaces_its_name_and_settings_and_gives_it_a_new_version()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var theme = await CreateAsync(person, UniqueName("Ocean"), """{"appearance.mode":"dark","appearance.depth":"strong"}""");
        var renamed = UniqueName("Lagoon");

        var saved = await OkAsync(await person.PutAsync(Path(theme.Id()), Theme(renamed, """{"appearance.accent":"#0A0B0C"}""", version: theme.Version())));

        saved.GetProperty("name").GetString().ShouldBe(renamed);
        SettingsKit.Map(saved.GetProperty("values")).ShouldBe(new Dictionary<string, string> { ["appearance.accent"] = "#0a0b0c" }, "what the form holds replaces what was there");
        saved.Id().ShouldBe(theme.Id());
        saved.GetProperty("scope").GetString().ShouldBe("personal");
        saved.Version().ShouldNotBe(theme.Version());

        (await OkAsync(await person.GetAsync(Path(theme.Id())))).GetRawText().ShouldBe(saved.GetRawText());
    }

    [Fact]
    public async Task A_save_of_a_stale_version_is_a_409_and_changes_nothing_even_when_it_would_have_changed_nothing()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var theme = await CreateAsync(person, UniqueName("Ocean"));
        var changed = await OkAsync(await person.PutAsync(Path(theme.Id()), Theme(UniqueName("Lagoon"), "{}", version: theme.Version())));

        using var stale = await person.PutAsync(Path(theme.Id()), Theme(UniqueName("Reef"), "{}", version: theme.Version()));
        using var unchanged = await person.PutAsync(Path(theme.Id()), Theme(changed.GetProperty("name").GetString()!, "{}", version: theme.Version()));

        await stale.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        await unchanged.ProblemAsync(HttpStatusCode.Conflict, "conflict.stale_record");
        (await OkAsync(await person.GetAsync(Path(theme.Id())))).GetRawText().ShouldBe(changed.GetRawText());
    }

    [Fact]
    public async Task A_save_that_does_not_say_which_version_it_was_made_from_is_refused()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var theme = await CreateAsync(person, UniqueName());

        using var response = await person.PutAsync(Path(theme.Id()), Theme(UniqueName(), "{}"));

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("version").ShouldBe(["Send the version of the theme you are changing."]);
    }

    [Fact]
    public async Task Saving_what_is_already_there_changes_nothing_not_even_the_version_and_the_row_is_not_written()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var theme = await CreateAsync(person, UniqueName("Ocean"), """{"appearance.mode":"dark","appearance.primary":"#abcdef"}""");
        var before = await AdminDb.RowsAsync("SELECT xmin::text, modified_at::text FROM administration.themes WHERE id = @id", ("id", theme.Id()));

        var saved = await OkAsync(await person.PutAsync(Path(theme.Id()), Theme(theme.GetProperty("name").GetString()!, """{"appearance.primary":"#ABCDEF","appearance.mode":"dark"}""", version: theme.Version())));

        saved.GetRawText().ShouldBe(theme.GetRawText());
        (await AdminDb.RowsAsync("SELECT xmin::text, modified_at::text FROM administration.themes WHERE id = @id", ("id", theme.Id()))).ShouldBe(before);
    }

    [Fact]
    public async Task A_theme_cannot_take_a_name_the_person_already_has_but_may_change_its_own_name_in_case_only()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var first = await CreateAsync(person, UniqueName("Ocean"));
        var second = await CreateAsync(person, UniqueName("Lagoon"));

        using var taken = await person.PutAsync(Path(second.Id()), Theme(first.GetProperty("name").GetString()!.ToUpperInvariant(), "{}", version: second.Version()));
        await taken.ProblemAsync(HttpStatusCode.Conflict, "theme.name_taken");

        var recased = await OkAsync(await person.PutAsync(Path(first.Id()), Theme(first.GetProperty("name").GetString()!.ToUpperInvariant(), """{"appearance.mode":"dark"}""", version: first.Version())));
        recased.GetProperty("name").GetString().ShouldBe(first.GetProperty("name").GetString()!.ToUpperInvariant());
    }

    [Fact]
    public async Task Who_a_theme_is_for_cannot_be_changed_by_saving_it()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var theme = await CreateAsync(person, UniqueName());

        using var response = await person.PutAsync(Path(theme.Id()), Theme(UniqueName(), "{}", scope: "organization", version: theme.Version()));

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["scope"]);
        (await OkAsync(await person.GetAsync(Path(theme.Id())))).GetProperty("scope").GetString().ShouldBe("personal");
    }

    // ---- deleting ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Deleting_a_theme_is_a_204_and_it_is_gone_from_every_read_and_kept_flagged_like_every_row()
    {
        var person = await SettingsKit.EveryoneAsync(platform);
        var theme = await CreateAsync(person, UniqueName());

        using var deleted = await person.DeleteAsync(Path(theme.Id()));
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await deleted.Content.ReadAsStringAsync(Ct)).ShouldBeEmpty();

        using var read = await person.GetAsync(Path(theme.Id()));
        await read.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
        IdsOf(await ListAsync(person)).ShouldNotContain(theme.Id());
        (await AdminDb.RowsAsync("SELECT is_deleted::text, deleted_by FROM administration.themes WHERE id = @id", ("id", theme.Id())))[0]
            .ShouldBe(["true", person.UserId.ToString(CultureInfo.InvariantCulture)]);

        using var again = await person.DeleteAsync(Path(theme.Id()));
        await again.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
    }

    // ---- whose they are ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Nobody_reads_changes_or_deletes_another_persons_theme_it_is_a_404_the_same_as_for_a_theme_that_is_not_there()
    {
        var ada = await SettingsKit.EveryoneAsync(platform);
        var grace = await SettingsKit.EveryoneAsync(platform);
        var theme = await CreateAsync(ada, UniqueName(), """{"appearance.mode":"dark"}""");

        using var read = await grace.GetAsync(Path(theme.Id()));
        using var change = await grace.PutAsync(Path(theme.Id()), Theme(UniqueName(), "{}", version: theme.Version()));
        using var remove = await grace.DeleteAsync(Path(theme.Id()));
        using var missing = await grace.GetAsync(Path(long.MaxValue - 1));

        var asked = await read.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
        await change.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
        await remove.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
        var absent = await missing.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
        asked.GetProperty("detail").GetString().ShouldBe(absent.GetProperty("detail").GetString(), "it cannot be told from one that does not exist");

        (await OkAsync(await ada.GetAsync(Path(theme.Id())))).GetRawText().ShouldBe(theme.GetRawText(), "and it is untouched");
    }

    [Fact]
    public async Task A_person_cannot_make_a_theme_for_somebody_else_by_naming_them()
    {
        var ada = await SettingsKit.EveryoneAsync(platform);
        var grace = await SettingsKit.EveryoneAsync(platform);

        using var response = await ada.PostAsync(Url, $"{{\"name\":\"{UniqueName()}\",\"values\":{{}},\"ownerUserId\":{grace.UserId},\"userId\":{grace.UserId}}}");

        var theme = await OkAsync(response, HttpStatusCode.Created);
        (await AdminDb.RowsAsync("SELECT owner_user_id FROM administration.themes WHERE id = @id", ("id", theme.Id())))[0][0].ShouldBe(ada.UserId.ToString(CultureInfo.InvariantCulture));
        IdsOf(await ListAsync(grace)).ShouldNotContain(theme.Id());
    }

    // ---- the organization's themes ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_a_person_who_may_change_the_organizations_defaults_makes_changes_and_deletes_an_organization_theme_and_everybody_may_read_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        var theme = await CreateAsync(administrator, UniqueName("Corporate"), """{"appearance.primary":"#112233"}""", scope: "organization");

        try
        {
            theme.GetProperty("scope").GetString().ShouldBe("organization");
            (await AdminDb.RowsAsync("SELECT scope, owner_user_id FROM administration.themes WHERE id = @id", ("id", theme.Id())))[0].ShouldBe(["organization", string.Empty], "the organization has no owner");

            // Everybody reads it and applies it.
            (await OkAsync(await person.GetAsync(Path(theme.Id())))).GetRawText().ShouldBe(theme.GetRawText());
            IdsOf(await ListAsync(person)).ShouldContain(theme.Id());

            // A person with no permission may not make, change or delete one: it is 403 (they can see it, so it is not a 404).
            using var make = await person.PostAsync(Url, Theme(UniqueName(), "{}", scope: "organization"));
            using var change = await person.PutAsync(Path(theme.Id()), Theme(UniqueName(), "{}", version: theme.Version()));
            using var remove = await person.DeleteAsync(Path(theme.Id()));
            foreach (var response in new[] { make, change, remove })
            {
                var problem = await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
                problem.GetProperty("detail").GetString().ShouldBe("Only a person who may change the organization defaults can change the organization's themes.");
            }

            (await OkAsync(await person.GetAsync(Path(theme.Id())))).GetRawText().ShouldBe(theme.GetRawText(), "and it is untouched");

            // The administrator changes it, and then deletes it.
            var saved = await OkAsync(await administrator.PutAsync(Path(theme.Id()), Theme(UniqueName("Corporate"), """{"appearance.primary":"#445566"}""", version: theme.Version())));
            SettingsKit.Map(saved.GetProperty("values"))["appearance.primary"].ShouldBe("#445566");
            (await administrator.DeleteAsync(Path(theme.Id()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            using var gone = await person.GetAsync(Path(theme.Id()));
            await gone.ProblemAsync(HttpStatusCode.NotFound, "theme.not_found");
        }
        finally
        {
            await SettingsKit.ForgetThemesAsync(theme.Id());
        }
    }

    [Fact]
    public async Task Another_administrator_changes_and_deletes_the_organizations_theme_the_first_made()
    {
        var first = await SettingsKit.AdministratorAsync(platform);
        var second = await SettingsKit.AdministratorAsync(platform);
        var theme = await CreateAsync(first, UniqueName("Corporate"), scope: "organization");

        try
        {
            (await OkAsync(await second.PutAsync(Path(theme.Id()), Theme(UniqueName("Corporate"), "{}", version: theme.Version())))).Id().ShouldBe(theme.Id());
            (await second.DeleteAsync(Path(theme.Id()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
        finally
        {
            await SettingsKit.ForgetThemesAsync(theme.Id());
        }
    }

    [Fact]
    public async Task The_organizations_theme_names_are_unique_among_themselves_and_not_against_a_persons_own()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        var name = UniqueName("Corporate");
        var theme = await CreateAsync(administrator, name, scope: "organization");

        try
        {
            using var taken = await administrator.PostAsync(Url, Theme(name.ToUpperInvariant(), "{}", scope: "organization"));
            var problem = await taken.ProblemAsync(HttpStatusCode.Conflict, "theme.name_taken");
            problem.FieldErrors("name").ShouldBe(["The organization already has a theme with this name. Choose a different one."]);

            // The administrator's own themes are their own, and a person's are theirs: the same word is not the same name.
            await CreateAsync(administrator, name);
            await CreateAsync(person, name);
        }
        finally
        {
            await SettingsKit.ForgetThemesAsync(theme.Id());
        }
    }

    [Fact]
    public async Task A_person_who_may_change_the_defaults_has_their_own_themes_beside_the_organizations_and_the_two_kinds_are_told_apart()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var mine = await CreateAsync(administrator, UniqueName("Mine"));
        var ours = await CreateAsync(administrator, UniqueName("Ours"), scope: "organization");

        try
        {
            var list = await ListAsync(administrator);

            list.EnumerateArray().Single(theme => theme.Id() == mine.Id()).GetProperty("scope").GetString().ShouldBe("personal");
            list.EnumerateArray().Single(theme => theme.Id() == ours.Id()).GetProperty("scope").GetString().ShouldBe("organization");
        }
        finally
        {
            await SettingsKit.ForgetThemesAsync(ours.Id());
        }
    }

    [Fact]
    public async Task Applying_a_theme_is_saving_its_values_as_ones_own_and_a_lock_still_wins()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        var theme = await CreateAsync(administrator, UniqueName("Corporate"), """{"appearance.depth":"strong","appearance.mode":"dark"}""", scope: "organization");

        try
        {
            // What the screen does: read the theme, and save its values among the person's own choices.
            var values = SettingsKit.Map(theme.GetProperty("values"));
            (await person.PutAsync(SettingsKit.PreferencesUrl, OwnChoices(values))).StatusCode.ShouldBe(HttpStatusCode.OK);
            SettingsKit.Map((await OkAsync(await person.GetAsync(SettingsKit.AppearanceUrl))).GetProperty("values"))["appearance.depth"].ShouldBe("strong");

            // The organization then locks the depth: the same save is refused, and the theme is still a theme.
            (await administrator.PutAsync(SettingsKit.DefaultsUrl, SettingsKit.Defaults(("appearance.depth", "default", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);
            using var refused = await person.PutAsync(SettingsKit.PreferencesUrl, OwnChoices(values));
            await refused.ProblemAsync(HttpStatusCode.BadRequest, "settings.locked");
            SettingsKit.Map((await OkAsync(await person.GetAsync(SettingsKit.AppearanceUrl))).GetProperty("values"))["appearance.depth"].ShouldBe("default");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync("appearance.depth");
            await SettingsKit.ForgetThemesAsync(theme.Id());
        }
    }

    private static string OwnChoices(Dictionary<string, string> values) =>
        SettingsKit.Choices([.. values.Select(pair => (pair.Key, (string?)pair.Value))]);

    // ---- the front door ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Through_the_gateway_the_application_makes_reads_changes_and_deletes_a_theme()
    {
        var visitor = await Visitor.SignInAsync(platform);
        var name = UniqueName("Ocean");

        using var made = await visitor.ThroughTheGatewayAsync(HttpMethod.Post, Url, Theme(name));
        var theme = await OkAsync(made, HttpStatusCode.Created);

        using var read = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, Path(theme.Id()));
        (await OkAsync(read)).GetRawText().ShouldBe(theme.GetRawText());

        using var changed = await visitor.ThroughTheGatewayAsync(HttpMethod.Put, Path(theme.Id()), Theme(UniqueName("Lagoon"), "{}", version: theme.Version()));
        (await OkAsync(changed)).Id().ShouldBe(theme.Id());

        using var list = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, Url);
        IdsOf(await OkAsync(list)).ShouldContain(theme.Id());

        using var removed = await visitor.ThroughTheGatewayAsync(HttpMethod.Delete, Path(theme.Id()));
        removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var invalid = await visitor.ThroughTheGatewayAsync(HttpMethod.Post, Url, Theme(UniqueName(), """{"appearance.mode":"blue"}"""));
        (await invalid.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["values.appearance.mode"]);
    }

    [Fact]
    public async Task It_belongs_to_the_person_and_not_to_a_company_so_a_company_that_is_gone_does_not_stop_it()
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = await person.SendAsync(HttpMethod.Get, Url, company: 987654321);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
