using System.Text;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>GET</c> and <c>PUT /api/v1/settings/organization-defaults</c> and the lock they put on <c>PUT /api/v1/settings/preferences</c>: who may, what is judged, what a save replaces, what it
/// writes when nothing changes, and a person's refusal when they try to choose what is locked. The policy is one for the whole test database: each test uses settings of its own and
/// takes them away in <c>finally</c>.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class OrganizationDefaultsTests(PlatformFixture platform)
{
    private const string Url = SettingsKit.DefaultsUrl;

    private static async Task<Dictionary<string, (string? Value, bool Locked)>> SettingsOfAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
        var body = await response.ReadJsonAsync();
        body.PropertyNames().ShouldBe(["settings"]);
        return body.GetProperty("settings").EnumerateObject().ToDictionary(
            property => property.Name,
            property =>
            {
                property.Value.PropertyNames().ShouldBe(["value", "locked"]);
                return (property.Value.GetProperty("value").GetString(), property.Value.GetProperty("locked").GetBoolean());
            },
            StringComparer.Ordinal);
    }

    private static async Task<long> LiveRowsAsync(string key) =>
        long.Parse((await AdminDb.RowsAsync("SELECT count(*) FROM administration.appearance_policies WHERE setting_key = @key AND NOT is_deleted", ("key", key)))[0][0], System.Globalization.CultureInfo.InvariantCulture);

    // ---- who may ask --------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    public async Task Without_signing_in_it_is_a_401(string verb)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(verb), Url);
        if (verb == "PUT")
        {
            request.Content = new StringContent(SettingsKit.Defaults(), Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    public async Task A_person_with_no_permission_is_refused_both_ways(string verb)
    {
        var person = await SettingsKit.EveryoneAsync(platform);

        using var response = verb == "GET" ? await person.GetAsync(Url) : await person.PutAsync(Url, SettingsKit.Defaults(("layout.radius", "round", true)));

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    [Fact]
    public async Task To_read_is_not_to_change_and_to_change_is_not_to_read()
    {
        var reader = await AdminPerson.CreateAsync(platform, PermissionCodes.Settings.OrganizationDefaults.View);
        var writer = await AdminPerson.CreateAsync(platform, PermissionCodes.Settings.OrganizationDefaults.Edit);
        string[] mine = ["layout.radius"];

        try
        {
            using (var read = await reader.GetAsync(Url))
            {
                read.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            using (var refused = await reader.PutAsync(Url, SettingsKit.Defaults(("layout.radius", "round", false))))
            {
                await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
            }

            using (var saved = await writer.PutAsync(Url, SettingsKit.Defaults(("layout.radius", "round", false))))
            {
                saved.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            using var cannotRead = await writer.GetAsync(Url);
            await cannotRead.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task While_a_password_change_is_still_required_nothing_is_allowed_whatever_the_permission()
    {
        var administrator = (await SettingsKit.AdministratorAsync(platform)).MustChangePassword();

        using var response = await administrator.GetAsync(Url);

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.password_change_required");
    }

    // ---- saving and reading ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_is_saved_is_read_back_exactly_and_the_answer_to_the_save_is_the_same()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["navbar.style", "sidebar.state", "appearance.text"];

        try
        {
            using var saved = await administrator.PutAsync(Url, SettingsKit.Defaults(("sidebar.state", "collapsed", true), ("navbar.style", "solid", false), ("appearance.text", "#1A1A1A", true)));
            var answer = await SettingsOfAsync(saved);

            using var read = await administrator.GetAsync(Url);
            var stored = await SettingsOfAsync(read);

            stored.ShouldBe(answer, ignoreOrder: true);
            stored["sidebar.state"].ShouldBe(("collapsed", true));
            stored["navbar.style"].ShouldBe(("solid", false));
            stored["appearance.text"].ShouldBe(("#1a1a1a", true));
            read.Headers.GetValues("Cache-Control").Single().ShouldBe("no-store");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task A_save_replaces_everything_so_a_setting_left_out_is_no_longer_said_anything_about()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["layout.radius", "layout.iconSize"];

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.radius", "round", true), ("layout.iconSize", "large", false)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var second = await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.iconSize", "small", false)));
            var answer = await SettingsOfAsync(second);

            answer.ContainsKey("layout.radius").ShouldBeFalse();
            answer["layout.iconSize"].ShouldBe(("small", false));
            using var read = await administrator.GetAsync(Url);
            (await SettingsOfAsync(read)).ContainsKey("layout.radius").ShouldBeFalse();
            (await LiveRowsAsync("layout.radius")).ShouldBe(0, "the row is kept, flagged, like every deleted row");
            (await AdminDb.RowsAsync("SELECT count(*) FROM administration.appearance_policies WHERE setting_key = 'layout.radius' AND is_deleted"))[0][0].ShouldNotBe("0");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task A_lock_with_no_value_is_kept_and_a_value_with_no_lock_is_kept_and_neither_is_nothing()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["sidebar.style", "navbar.height", "layout.fieldStyle"];

        try
        {
            using var saved = await administrator.PutAsync(Url, """
                {"settings":{"sidebar.style":{"value":null,"locked":true},"navbar.height":{"value":"tall"},"layout.fieldStyle":{"value":null,"locked":false}}}
                """);
            var answer = await SettingsOfAsync(saved);

            answer["sidebar.style"].ShouldBe((null, true));
            answer["navbar.height"].ShouldBe(("tall", false), "a lock that is left out is not a lock");
            answer.ContainsKey("layout.fieldStyle").ShouldBeFalse("no value and no lock says nothing, so nothing is kept");
            (await LiveRowsAsync("layout.fieldStyle")).ShouldBe(0);
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task An_entry_of_null_says_nothing_either()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["layout.iconSize"];

        try
        {
            using var saved = await administrator.PutAsync(Url, """{"settings":{"layout.iconSize":null}}""");

            (await SettingsOfAsync(saved)).ContainsKey("layout.iconSize").ShouldBeFalse();
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task Saving_the_same_defaults_again_changes_nothing_not_even_a_row_and_says_nothing_in_the_log()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var body = SettingsKit.Defaults(("layout.cardStyle", "flat", true), ("navbar.height", "compact", false));
        string[] mine = ["layout.cardStyle", "navbar.height"];

        try
        {
            (await administrator.PutAsync(Url, body)).StatusCode.ShouldBe(HttpStatusCode.OK);
            var before = await AdminDb.RowsAsync("SELECT id, xmin::text, modified_at::text FROM administration.appearance_policies WHERE setting_key = ANY(@keys) AND NOT is_deleted ORDER BY id", ("keys", mine));

            var seen = await ActivityWatch.DuringAsync(platform, async () =>
            {
                (await administrator.PutAsync(Url, body)).StatusCode.ShouldBe(HttpStatusCode.OK);
                (await administrator.PutAsync(Url, SettingsKit.Defaults(("navbar.height", "compact", false), ("layout.cardStyle", "flat", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);
            });

            var after = await AdminDb.RowsAsync("SELECT id, xmin::text, modified_at::text FROM administration.appearance_policies WHERE setting_key = ANY(@keys) AND NOT is_deleted ORDER BY id", ("keys", mine));
            after.Select(row => string.Join('|', row)).ShouldBe(before.Select(row => string.Join('|', row)), "the rows were not written");
            seen.ShouldBeEmpty("a save that changes nothing records nothing");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task The_rows_are_stamped_by_the_platform_with_the_person_who_saved_them()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["layout.tableStyle"];

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.tableStyle", "striped", false)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            var row = (await AdminDb.RowsAsync("SELECT created_by, is_deleted::text, default_value, is_locked::text FROM administration.appearance_policies WHERE setting_key = 'layout.tableStyle' AND NOT is_deleted"))[0];

            row.ShouldBe([administrator.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture), "false", "striped", "false"]);
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    // ---- refusing what is wrong ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_setting_that_does_not_exist_and_a_value_that_is_not_allowed_are_refused_by_name_and_nothing_is_changed()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["navbar.style"];

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("navbar.style", "solid", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var response = await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.radius", "huge", false), ("appearance.accent", "red", true), ("nonsense", "x", false), ("navbar.style", "glass", false)));

            var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
            problem.FieldsOf().ShouldBe(["settings.appearance.accent", "settings.layout.radius", "settings.nonsense"]);
            problem.FieldErrors("settings.layout.radius").ShouldBe(["Use one of: sharp, default, round."]);
            problem.FieldErrors("settings.appearance.accent").ShouldBe(["Use a colour written as # and six hexadecimal digits, for example #1a73e8."]);
            problem.FieldErrors("settings.nonsense").ShouldBe(["This setting does not exist."]);

            using var read = await administrator.GetAsync(Url);
            (await SettingsOfAsync(read))["navbar.style"].ShouldBe(("solid", true), "a refused save changes nothing, the good entry in it included");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Theory]
    [InlineData("""{"settings":{"layout.radius":{"value":5,"locked":false}}}""")]
    [InlineData("""{"settings":{"layout.radius":{"value":true}}}""")]
    [InlineData("""{"settings":{"layout.radius":{"value":["round"]}}}""")]
    [InlineData("""{"settings":{"layout.radius":{"value":{"a":1}}}}""")]
    public async Task A_value_that_is_not_text_is_refused_by_name(string body)
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        using var response = await administrator.PutAsync(Url, body);

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldsOf().ShouldBe(["settings.layout.radius"]);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"settings":null}""")]
    public async Task A_save_that_sends_no_settings_at_all_is_refused_and_says_so(string body)
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        using var response = await administrator.PutAsync(Url, body);

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["settings"]);
    }

    [Theory]
    [InlineData("""{"settings":[]}""")]
    [InlineData("""{"settings":"dark"}""")]
    [InlineData("""{"settings":{"layout.radius":"round"}}""")]
    [InlineData("""{"settings":{"layout.radius":{"locked":"yes"}}}""")]
    [InlineData("[1,2]")]
    [InlineData("not json at all")]
    [InlineData("")]
    public async Task A_body_that_is_not_the_agreed_shape_is_a_400_in_the_standard_form_with_nothing_of_the_framework_in_it(string body)
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        using var response = await administrator.PutAsync(Url, body);

        var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.GetProperty("errors").EnumerateObject().ShouldNotBeEmpty();
        (await AdminDb.RowsAsync("SELECT count(*) FROM administration.appearance_policies WHERE is_deleted = false AND created_by = @user", ("user", administrator.UserId)))[0][0].ShouldBe("0");
    }

    [Fact]
    public async Task More_settings_than_could_be_meant_are_refused_without_listing_them_all()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var many = string.Join(',', Enumerable.Range(0, 101).Select(number => $"\"key{number}\":{{\"value\":\"x\"}}"));

        using var response = await administrator.PutAsync(Url, "{\"settings\":{" + many + "}}");

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["settings"]);
    }

    // ---- the lock on a person's own choices --------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_who_chooses_a_setting_that_is_locked_is_refused_by_name_with_the_code_that_says_why_and_nothing_is_changed()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["layout.radius"];

        try
        {
            (await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("appearance.mode", "dark")))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.radius", "round", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var response = await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.radius", "sharp"), ("appearance.mode", "light")));

            var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "settings.locked");
            problem.FieldsOf().ShouldBe(["settings.layout.radius"]);
            problem.FieldErrors("settings.layout.radius").ShouldBe(["This setting is set by your organization and cannot be changed."]);

            using var read = await person.GetAsync(SettingsKit.PreferencesUrl);
            (await read.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{"appearance.mode":"dark"}}""", "the refused save changed nothing, the setting that was not locked included");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task Choosing_the_value_the_organization_has_locked_is_still_choosing_it_and_is_refused()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["layout.cardStyle"];

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.cardStyle", "flat", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var response = await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.cardStyle", "flat")));

            await response.ProblemAsync(HttpStatusCode.BadRequest, "settings.locked");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task A_null_for_a_locked_setting_is_no_choice_and_the_rest_of_the_save_goes_through()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["navbar.position"];

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("navbar.position", "fixed", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var response = await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("navbar.position", null), ("typography.weight", "medium")));

            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{"typography.weight":"medium"}}""");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task What_a_person_saved_before_the_lock_is_kept_until_they_save_again_without_it_and_a_save_of_other_things_goes_through()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["layout.iconSize"];

        try
        {
            (await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.iconSize", "large"), ("typography.scale", "large")))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.iconSize", "small", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using (var kept = await person.GetAsync(SettingsKit.PreferencesUrl))
            {
                (await kept.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{"layout.iconSize":"large","typography.scale":"large"}}""", "locking does not delete what people chose");
            }

            using var saved = await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("typography.scale", "small")));

            saved.StatusCode.ShouldBe(HttpStatusCode.OK, "a save that does not hold the locked setting is not refused, and replaces the whole set as it always did");
            (await saved.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{"typography.scale":"small"}}""");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task Every_problem_of_a_save_is_reported_at_once_and_a_locked_setting_makes_the_code_the_one_that_says_so()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["layout.radius", "sidebar.position"];

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.radius", "round", true), ("sidebar.position", null, true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var response = await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.radius", "sharp"), ("sidebar.position", "end"), ("appearance.mode", "blue"), ("nonsense", "x")));

            var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "settings.locked");
            problem.FieldsOf().ShouldBe(["settings.appearance.mode", "settings.layout.radius", "settings.nonsense", "settings.sidebar.position"]);
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task A_value_that_is_wrong_is_reported_as_wrong_and_not_as_locked_even_for_a_locked_setting()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["layout.radius"];

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.radius", "round", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var response = await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.radius", "huge")));

            var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
            problem.FieldErrors("settings.layout.radius").ShouldBe(["Use one of: sharp, default, round."]);
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task A_person_may_choose_again_the_moment_the_lock_is_lifted()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var person = await SettingsKit.EveryoneAsync(platform);
        string[] mine = ["layout.fieldStyle"];

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.fieldStyle", "inset", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.fieldStyle", "outlined")))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

            (await administrator.PutAsync(Url, SettingsKit.Defaults(("layout.fieldStyle", "inset", false)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            (await person.PutAsync(SettingsKit.PreferencesUrl, SettingsKit.Choices(("layout.fieldStyle", "outlined")))).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task The_lock_is_the_same_through_the_gateway()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        var visitor = await Visitor.SignInAsync(platform);
        string[] mine = ["navbar.style"];

        try
        {
            (await administrator.PutAsync(Url, SettingsKit.Defaults(("navbar.style", "glass", true)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var refused = await visitor.ThroughTheGatewayAsync(HttpMethod.Put, SettingsKit.PreferencesUrl, SettingsKit.Choices(("navbar.style", "solid")));

            await refused.ProblemAsync(HttpStatusCode.BadRequest, "settings.locked");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    // ---- two administrators at once ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Two_first_saves_of_the_same_setting_that_collide_both_succeed_and_leave_one_row_the_later_one_winning()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["layout.contentWidth"];

        try
        {
            var (connection, transaction) = await AdminDb.OpenTransactionAsync();
            await using (connection)
            await using (transaction)
            {
                // The other administrator has made the row of this setting and has not committed yet: this request cannot see it, and will try to make it too.
                await AdminDb.ExecuteAsync(
                    connection,
                    transaction,
                    "INSERT INTO administration.appearance_policies (id, setting_key, default_value, is_locked, created_by, created_at) VALUES (nextval('administration.id_hilo'), 'layout.contentWidth', 'narrow', false, 1, now())");

                var pending = administrator.PutAsync(Url, SettingsKit.Defaults(("layout.contentWidth", "wide", true)));
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                using var response = await pending;
                (await SettingsOfAsync(response))["layout.contentWidth"].ShouldBe(("wide", true));
            }

            (await LiveRowsAsync("layout.contentWidth")).ShouldBe(1, "one row for the setting: the second save found the first and updated it");
            using var read = await administrator.GetAsync(Url);
            (await SettingsOfAsync(read))["layout.contentWidth"].ShouldBe(("wide", true));
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task Several_saves_at_the_same_moment_all_succeed_and_leave_one_whole_set()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        string[] mine = ["layout.radius", "layout.iconSize"];
        string[] bodies =
        [
            SettingsKit.Defaults(("layout.radius", "round", false)),
            SettingsKit.Defaults(("layout.radius", "sharp", true), ("layout.iconSize", "large", false)),
            SettingsKit.Defaults(("layout.iconSize", "small", true)),
        ];

        try
        {
            var responses = await Task.WhenAll(bodies.Select(body => administrator.PutAsync(Url, body)));
            foreach (var response in responses)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
                response.Dispose();
            }

            (await LiveRowsAsync("layout.radius")).ShouldBeLessThanOrEqualTo(1);
            (await LiveRowsAsync("layout.iconSize")).ShouldBeLessThanOrEqualTo(1);

            using var read = await administrator.GetAsync(Url);
            var stored = (await SettingsOfAsync(read)).Where(pair => mine.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
            var possible = new[]
            {
                new Dictionary<string, (string?, bool)> { ["layout.radius"] = ("round", false) },
                new Dictionary<string, (string?, bool)> { ["layout.radius"] = ("sharp", true), ["layout.iconSize"] = ("large", false) },
                new Dictionary<string, (string?, bool)> { ["layout.iconSize"] = ("small", true) },
            };
            var matches = possible.Any(candidate => candidate.Count == stored.Count && candidate.All(pair => stored.TryGetValue(pair.Key, out var value) && value.Value == pair.Value.Item1 && value.Locked == pair.Value.Item2));
            matches.ShouldBeTrue("exactly one of the three sets, not a mixture");
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    // ---- the front door ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Through_the_gateway_an_administrator_reads_and_saves_the_defaults()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        using var client = platform.Gateway.CreateClient();
        string[] mine = ["layout.radius"];

        async Task<HttpResponseMessage> SendAsync(HttpMethod method, string? json)
        {
            using var request = new HttpRequestMessage(method, Url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", administrator.Token);
            if (json is not null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return await client.SendAsync(request, Ct);
        }

        try
        {
            using var saved = await SendAsync(HttpMethod.Put, SettingsKit.Defaults(("layout.radius", "round", true)));
            (await SettingsOfAsync(saved))["layout.radius"].ShouldBe(("round", true));

            using var invalid = await SendAsync(HttpMethod.Put, SettingsKit.Defaults(("layout.radius", "huge", true)));
            (await invalid.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["settings.layout.radius"]);

            using var read = await SendAsync(HttpMethod.Get, null);
            (await SettingsOfAsync(read))["layout.radius"].ShouldBe(("round", true));
        }
        finally
        {
            await SettingsKit.ForgetOrganizationDefaultsAsync(mine);
        }
    }

    [Fact]
    public async Task It_belongs_to_the_organization_and_not_to_a_company_so_a_company_that_is_gone_does_not_stop_it()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        using var response = await administrator.SendAsync(HttpMethod.Get, Url, company: 987654321);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
