using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>GET, PUT and DELETE /api/v1/settings/preferences</c>: a person's own appearance choices, through real HTTP, with real sign-ins, on the
/// real database. Whatever is sent is judged by the registry; whatever is kept belongs to the person the access token names, and to nobody else.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class PreferencesTests(PlatformFixture platform)
{
    private const string Url = "/api/v1/settings/preferences";

    private sealed record Row(long Id, bool IsDeleted, string Settings, DateTimeOffset? ModifiedAt, long CreatedBy);

    private Task<Visitor> NewVisitorAsync(bool mustChangePassword = false) => Visitor.SignInAsync(platform, mustChangePassword);

    /// <summary>A body with one setting, the value given as JSON text.</summary>
    private static string Body(string key, string valueJson) => "{\"settings\":{" + JsonSerializer.Serialize(key) + ":" + valueJson + "}}";

    private static Task<HttpResponseMessage> GetAsync(Visitor visitor) => visitor.AtAdministrationAsync(HttpMethod.Get, Url);

    private static Task<HttpResponseMessage> PutAsync(Visitor visitor, string json) => visitor.AtAdministrationAsync(HttpMethod.Put, Url, json);

    private static Task<HttpResponseMessage> DeleteAsync(Visitor visitor) => visitor.AtAdministrationAsync(HttpMethod.Delete, Url);

    /// <summary>The settings of an answer, after checking that it has the agreed shape: an object with only <c>settings</c> in it.</summary>
    private static async Task<Dictionary<string, string>> SettingsOfAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var body = await response.ReadJsonAsync();
        body.PropertyNames().ShouldBe(["settings"]);
        return body.GetProperty("settings").EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetString()!);
    }

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        return await response.ReadJsonAsync();
    }

    private static string[] ErrorKeys(JsonElement problem) => [.. problem.GetProperty("errors").EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)];

    private static async Task<List<Row>> RowsAsync(long userId)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT id, is_deleted, settings::text, modified_at, created_by FROM administration.user_preferences WHERE user_id = @user ORDER BY id", connection);
        command.Parameters.AddWithValue("user", userId);

        var rows = new List<Row>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            rows.Add(new Row(reader.GetInt64(0), reader.GetBoolean(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3), reader.GetInt64(4)));
        }

        return rows;
    }

    private static async Task<List<(string Type, string? Module, string? Section, long? UserId, string Description, string? Old, string? New)>> LogOfAsync(long recordId)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT activity_type, module_name, section_name, user_id, action_description, old_values::text, new_values::text
            FROM activity.activity_logs WHERE entity_name = 'UserPreference' AND record_id = @record ORDER BY id
            """, connection);
        command.Parameters.AddWithValue("record", recordId.ToString(CultureInfo.InvariantCulture));

        var rows = new List<(string, string?, string?, long?, string, string?, string?)>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            rows.Add((reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetInt64(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return rows;
    }

    /// <summary>A transaction of someone else, as the owner, that is still open: what the other window of the same person would be in the middle of.</summary>
    private static async Task<(NpgsqlConnection Connection, NpgsqlTransaction Transaction)> OpenTransactionAsync()
    {
        var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        return (connection, await connection.BeginTransactionAsync(Ct));
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>
    /// Waits until a request of the service is stuck behind that transaction (PostgreSQL says so: a transaction id lock that is not granted), so the
    /// moment to commit it is the moment the request has read the old state and tried to write: the race, made to happen every time.
    /// </summary>
    private static async Task WaitUntilARequestIsBlockedAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        var clock = Stopwatch.StartNew();

        while (clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE locktype = 'transactionid' AND NOT granted", connection);
            if ((long)(await command.ExecuteScalarAsync(Ct))! > 0)
            {
                return;
            }

            await Task.Delay(20, Ct);
        }

        Assert.Fail("the request never reached the lock the test was holding");
    }

    // --- who may ask ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Without_signing_in_every_verb_is_a_401_the_application_can_recognise(string verb)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(verb), Url);
        if (verb == "PUT")
        {
            request.Content = new StringContent("""{"settings":{"appearance.mode":"dark"}}""", Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, Ct);

        (await ProblemAsync(response, HttpStatusCode.Unauthorized)).StringProperty("code").ShouldBe("auth.unauthenticated");
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task While_a_password_change_is_still_required_every_verb_is_refused_and_nothing_is_kept(string verb)
    {
        var visitor = await NewVisitorAsync(mustChangePassword: true);
        var json = verb == "PUT" ? """{"settings":{"appearance.mode":"dark"}}""" : null;

        using var response = await visitor.AtAdministrationAsync(new HttpMethod(verb), Url, json);

        (await ProblemAsync(response, HttpStatusCode.Forbidden)).StringProperty("code").ShouldBe("auth.password_change_required");
        (await RowsAsync(visitor.User.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Any_signed_in_person_may_keep_their_own_choices_with_no_permission_at_all()
    {
        var visitor = await NewVisitorAsync();

        using var response = await PutAsync(visitor, """{"settings":{"appearance.mode":"dark"}}""");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // --- reading -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_who_has_chosen_nothing_gets_an_empty_set()
    {
        var visitor = await NewVisitorAsync();

        using var response = await GetAsync(visitor);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{}}""");
    }

    [Fact]
    public async Task What_is_saved_is_read_back_exactly_and_in_the_agreed_shape()
    {
        var visitor = await NewVisitorAsync();

        using var saved = await PutAsync(visitor, """{"settings":{"typography.scale":"large","appearance.mode":"dark"}}""");
        (await saved.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{"appearance.mode":"dark","typography.scale":"large"}}""");

        using var read = await GetAsync(visitor);
        (await read.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{"appearance.mode":"dark","typography.scale":"large"}}""");
        read.Headers.GetValues("Cache-Control").Single().ShouldBe("no-store", "a person's choices are theirs: never kept by a cache");
    }

    // --- writing -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_key_can_be_saved_and_a_colour_is_kept_in_lower_case()
    {
        var visitor = await NewVisitorAsync();
        const string body = """
            {"settings":{"appearance.mode":"system","appearance.density":"compact","appearance.effects":"reduced","appearance.primary":"#1A73E8","typography.scale":"larger"}}
            """;

        using var saved = await PutAsync(visitor, body);

        // In key order, which is the order the answer is written in.
        (await SettingsOfAsync(saved)).ShouldBe(new Dictionary<string, string>
        {
            ["appearance.density"] = "compact",
            ["appearance.effects"] = "reduced",
            ["appearance.mode"] = "system",
            ["appearance.primary"] = "#1a73e8",
            ["typography.scale"] = "larger",
        });
        (await SettingsOfAsync(await GetAsync(visitor))).Count.ShouldBe(5);
        (await RowsAsync(visitor.User.Id)).Single().Settings.ShouldContain("#1a73e8");
    }

    [Fact]
    public async Task Saving_again_replaces_the_whole_set_so_what_is_left_out_is_forgotten()
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark","appearance.density":"compact"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var second = await PutAsync(visitor, """{"settings":{"typography.scale":"small"}}""");

        (await SettingsOfAsync(second)).ShouldBe(new Dictionary<string, string> { ["typography.scale"] = "small" });
        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBe(new Dictionary<string, string> { ["typography.scale"] = "small" });
        (await RowsAsync(visitor.User.Id)).Count.ShouldBe(1, "the same row, updated: the person has one row");
    }

    [Fact]
    public async Task A_null_means_no_explicit_value_and_the_key_is_dropped()
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark","typography.scale":"large"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await PutAsync(visitor, """{"settings":{"appearance.mode":"dark","typography.scale":null,"appearance.density":null}}""");

        (await SettingsOfAsync(response)).ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark" });
        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark" });
    }

    [Fact]
    public async Task A_set_of_nothing_but_nulls_leaves_the_person_with_nothing_chosen()
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await PutAsync(visitor, """{"settings":{"appearance.mode":null}}""");

        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{}}""");
        (await GetAsync(visitor).ContinueWith(task => task.Result.Content.ReadAsStringAsync(Ct)).Unwrap()).ShouldBe("""{"settings":{}}""");
    }

    [Fact]
    public async Task An_empty_set_is_allowed_and_is_the_same_as_a_reset()
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await PutAsync(visitor, """{"settings":{}}""");

        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{}}""");
        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBeEmpty();
        (await RowsAsync(visitor.User.Id)).ShouldAllBe(row => row.IsDeleted, "no live row holds nothing");
    }

    [Fact]
    public async Task An_empty_set_for_a_person_who_has_nothing_is_fine_and_creates_nothing()
    {
        var visitor = await NewVisitorAsync();

        using var response = await PutAsync(visitor, """{"settings":{}}""");

        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{}}""");
        (await RowsAsync(visitor.User.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Saving_the_same_set_again_changes_nothing_not_even_the_row()
    {
        var visitor = await NewVisitorAsync();
        const string body = """{"settings":{"appearance.mode":"dark","appearance.primary":"#ABCDEF"}}""";

        (await PutAsync(visitor, body)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var first = (await RowsAsync(visitor.User.Id)).Single();
        (await PutAsync(visitor, body)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await PutAsync(visitor, """{"settings":{"appearance.primary":"#abcdef","appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var rows = await RowsAsync(visitor.User.Id);
        rows.Count.ShouldBe(1);
        rows[0].Id.ShouldBe(first.Id);
        rows[0].ModifiedAt.ShouldBeNull("nothing was updated, so nothing was stamped and nothing was recorded");
    }

    [Fact]
    public async Task The_row_is_stamped_by_the_platform_with_the_person_who_made_it()
    {
        var visitor = await NewVisitorAsync();

        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var row = (await RowsAsync(visitor.User.Id)).Single();
        row.CreatedBy.ShouldBe(visitor.User.Id);
        row.IsDeleted.ShouldBeFalse();
    }

    // --- refusing what is wrong ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_value_that_is_not_allowed_is_a_400_naming_the_field_and_nothing_is_changed()
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.density":"compact"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await PutAsync(visitor, """{"settings":{"appearance.mode":"blue","appearance.density":"cozy"}}""");

        var problem = await ProblemAsync(response, HttpStatusCode.BadRequest);
        problem.StringProperty("code").ShouldBe("validation_failed");
        problem.GetProperty("status").GetInt32().ShouldBe(400);
        problem.StringProperty("correlationId").ShouldNotBeNullOrEmpty();
        ErrorKeys(problem).ShouldBe(["settings.appearance.density", "settings.appearance.mode"], "one field error per bad key, keyed settings.<key>");
        problem.GetProperty("errors").GetProperty("settings.appearance.mode").EnumerateArray().Single().GetString().ShouldBe("Use one of: light, dark, system.");

        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBe(new Dictionary<string, string> { ["appearance.density"] = "compact" }, "a refused save changes nothing");
    }

    [Theory]
    [InlineData("#fff")]
    [InlineData("1a73e8")]
    [InlineData("#1a73e8ff")]
    [InlineData("blue")]
    public async Task A_colour_must_be_hash_and_six_hexadecimal_digits(string colour)
    {
        var visitor = await NewVisitorAsync();

        using var response = await PutAsync(visitor, Body("appearance.primary", JsonSerializer.Serialize(colour)));

        var problem = await ProblemAsync(response, HttpStatusCode.BadRequest);
        ErrorKeys(problem).ShouldBe(["settings.appearance.primary"]);
        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_key_that_does_not_exist_is_refused_by_name()
    {
        var visitor = await NewVisitorAsync();

        using var response = await PutAsync(visitor, """{"settings":{"appearance.mode":"dark","appearance.colour":"red","foo.bar":"x"}}""");

        var problem = await ProblemAsync(response, HttpStatusCode.BadRequest);
        problem.StringProperty("code").ShouldBe("validation_failed");
        ErrorKeys(problem).ShouldBe(["settings.appearance.colour", "settings.foo.bar"]);
        problem.GetProperty("errors").GetProperty("settings.foo.bar").EnumerateArray().Single().GetString().ShouldBe("This setting does not exist.");
        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBeEmpty("the good key is not kept either: the whole save is refused");
    }

    [Fact]
    public async Task A_key_in_the_wrong_case_is_not_the_key_and_is_reported_as_it_was_sent()
    {
        var visitor = await NewVisitorAsync();

        using var response = await PutAsync(visitor, """{"settings":{"Appearance.Mode":"dark"}}""");

        ErrorKeys(await ProblemAsync(response, HttpStatusCode.BadRequest)).ShouldBe(["settings.Appearance.Mode"]);
    }

    [Fact]
    public async Task An_unknown_key_is_refused_even_with_a_null_value()
    {
        var visitor = await NewVisitorAsync();

        using var response = await PutAsync(visitor, """{"settings":{"nonsense":null}}""");

        ErrorKeys(await ProblemAsync(response, HttpStatusCode.BadRequest)).ShouldBe(["settings.nonsense"]);
    }

    [Theory]
    [InlineData("5")]
    [InlineData("true")]
    [InlineData("""{"a":1}""")]
    [InlineData("""["dark"]""")]
    public async Task A_value_that_is_not_text_is_refused(string value)
    {
        var visitor = await NewVisitorAsync();

        using var response = await PutAsync(visitor, Body("appearance.mode", value));

        ErrorKeys(await ProblemAsync(response, HttpStatusCode.BadRequest)).ShouldBe(["settings.appearance.mode"]);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"settings":null}""")]
    public async Task A_save_that_sends_no_settings_at_all_is_refused_and_says_so(string body)
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await PutAsync(visitor, body);

        var problem = await ProblemAsync(response, HttpStatusCode.BadRequest);
        problem.StringProperty("code").ShouldBe("validation_failed");
        ErrorKeys(problem).ShouldBe(["settings"]);
        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark" }, "a missing set must not be taken for an empty one");
    }

    [Theory]
    [InlineData("""{"settings":[]}""")]
    [InlineData("""{"settings":"dark"}""")]
    [InlineData("""{"settings":5}""")]
    [InlineData("[1,2]")]
    [InlineData("not json at all")]
    [InlineData("")]
    public async Task A_body_that_is_not_the_agreed_shape_is_a_400_in_the_standard_form_with_nothing_of_the_framework_in_it(string body)
    {
        var visitor = await NewVisitorAsync();

        using var response = await PutAsync(visitor, body);

        var problem = await ProblemAsync(response, HttpStatusCode.BadRequest);
        problem.StringProperty("code").ShouldBe("validation_failed");
        problem.GetProperty("errors").EnumerateObject().ShouldNotBeEmpty();
        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain("System.", Case.Sensitive);
        (await RowsAsync(visitor.User.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task More_settings_than_could_be_meant_are_refused_without_listing_them_all()
    {
        var visitor = await NewVisitorAsync();
        var many = string.Join(',', Enumerable.Range(0, 101).Select(number => $"\"key{number}\":\"x\""));

        using var response = await PutAsync(visitor, "{\"settings\":{" + many + "}}");

        var problem = await ProblemAsync(response, HttpStatusCode.BadRequest);
        ErrorKeys(problem).ShouldBe(["settings"]);
    }

    // --- resetting ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Deleting_forgets_every_choice_and_a_later_save_works_again()
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark","typography.scale":"large"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        using (var deleted = await DeleteAsync(visitor))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await deleted.Content.ReadAsStringAsync(Ct)).ShouldBeEmpty();
        }

        (await GetAsync(visitor).ContinueWith(task => task.Result.Content.ReadAsStringAsync(Ct)).Unwrap()).ShouldBe("""{"settings":{}}""");

        using var again = await PutAsync(visitor, """{"settings":{"appearance.density":"compact"}}""");
        (await SettingsOfAsync(again)).ShouldBe(new Dictionary<string, string> { ["appearance.density"] = "compact" });
        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBe(new Dictionary<string, string> { ["appearance.density"] = "compact" });

        var rows = await RowsAsync(visitor.User.Id);
        rows.Count(row => !row.IsDeleted).ShouldBe(1);
        rows.Count(row => row.IsDeleted).ShouldBe(1, "the reset row is kept and flagged, like every deleted row");
    }

    [Fact]
    public async Task Deleting_when_there_is_nothing_to_delete_is_just_as_fine_and_may_be_repeated()
    {
        var visitor = await NewVisitorAsync();

        (await DeleteAsync(visitor)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"light"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await DeleteAsync(visitor)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await DeleteAsync(visitor)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBeEmpty();
    }

    // --- whose they are ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Two_people_never_see_or_change_each_others_choices()
    {
        var ada = await NewVisitorAsync();
        var grace = await NewVisitorAsync();

        (await PutAsync(ada, """{"settings":{"appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SettingsOfAsync(await GetAsync(grace))).ShouldBeEmpty();

        (await PutAsync(grace, """{"settings":{"appearance.mode":"light","typography.scale":"small"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SettingsOfAsync(await GetAsync(ada))).ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark" });

        (await DeleteAsync(grace)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SettingsOfAsync(await GetAsync(ada))).ShouldBe(new Dictionary<string, string> { ["appearance.mode"] = "dark" });
        (await SettingsOfAsync(await GetAsync(grace))).ShouldBeEmpty();

        (await RowsAsync(ada.User.Id)).Single().CreatedBy.ShouldBe(ada.User.Id);
        (await RowsAsync(grace.User.Id)).ShouldAllBe(row => row.CreatedBy == grace.User.Id);
    }

    [Fact]
    public async Task The_request_cannot_name_a_person_so_a_user_id_in_the_body_is_not_taken_for_one()
    {
        var ada = await NewVisitorAsync();
        var grace = await NewVisitorAsync();

        // Extra fields are not part of the agreed body: they are ignored, and the person is the one the token names.
        (await PutAsync(ada, "{\"userId\":" + grace.User.Id.ToString(CultureInfo.InvariantCulture) + ",\"settings\":{\"appearance.mode\":\"dark\"}}")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await RowsAsync(grace.User.Id)).ShouldBeEmpty();
        (await RowsAsync(ada.User.Id)).Single().Settings.ShouldContain("dark");
    }

    [Fact]
    public async Task Several_windows_saving_at_the_same_moment_for_a_new_person_all_succeed_and_leave_one_whole_set()
    {
        var visitor = await NewVisitorAsync();
        string[] bodies =
        [
            """{"settings":{"appearance.mode":"dark"}}""",
            """{"settings":{"appearance.mode":"light","typography.scale":"large"}}""",
            """{"settings":{"appearance.density":"compact","appearance.effects":"off"}}""",
        ];

        var responses = await Task.WhenAll(bodies.Select(body => PutAsync(visitor, body)));

        foreach (var response in responses)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            response.Dispose();
        }

        var final = await SettingsOfAsync(await GetAsync(visitor));
        string[][] possible =
        [
            ["appearance.mode=dark"],
            ["appearance.mode=light", "typography.scale=large"],
            ["appearance.density=compact", "appearance.effects=off"],
        ];
        possible.Select(set => string.Join(';', set)).ShouldContain(string.Join(';', final.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}")), "exactly one of the three sets, not a mixture");
        (await RowsAsync(visitor.User.Id)).Count(row => !row.IsDeleted).ShouldBe(1);
    }

    // --- the same person in two windows, made to collide -----------------------------------------------------------------------------

    [Fact]
    public async Task Two_first_saves_that_collide_on_the_new_row_both_succeed_the_later_one_replacing_the_earlier()
    {
        var visitor = await NewVisitorAsync();
        var (connection, transaction) = await OpenTransactionAsync();
        await using (connection)
        await using (transaction)
        {
            // The other window has created the person's row, and has not committed yet: this request cannot see it, and will try to create it too.
            await ExecuteAsync(connection, transaction, """
                INSERT INTO administration.user_preferences (id, user_id, settings, created_by, created_at)
                VALUES (nextval('administration.id_hilo'), @user, '{"appearance.mode":"light"}', 1, now())
                """, ("user", visitor.User.Id));

            var pending = PutAsync(visitor, """{"settings":{"typography.scale":"large"}}""");
            await WaitUntilARequestIsBlockedAsync();
            await transaction.CommitAsync(Ct);

            using var response = await pending;
            (await SettingsOfAsync(response)).ShouldBe(new Dictionary<string, string> { ["typography.scale"] = "large" });
        }

        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBe(new Dictionary<string, string> { ["typography.scale"] = "large" });
        var rows = await RowsAsync(visitor.User.Id);
        rows.Count.ShouldBe(1, "one row for the person: the second save found the first and updated it");
        rows[0].CreatedBy.ShouldBe(1);
        rows[0].ModifiedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_save_that_meets_a_change_made_a_moment_before_starts_again_from_what_is_there_now()
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var (connection, transaction) = await OpenTransactionAsync();
        await using (connection)
        await using (transaction)
        {
            // The other window is in the middle of changing the same row; this request has read the old version and will try to change it too.
            await ExecuteAsync(connection, transaction, """UPDATE administration.user_preferences SET settings = '{"appearance.density":"compact"}' WHERE user_id = @user AND NOT is_deleted""", ("user", visitor.User.Id));

            var pending = PutAsync(visitor, """{"settings":{"typography.scale":"small"}}""");
            await WaitUntilARequestIsBlockedAsync();
            await transaction.CommitAsync(Ct);

            using var response = await pending;
            (await SettingsOfAsync(response)).ShouldBe(new Dictionary<string, string> { ["typography.scale"] = "small" }, "a save replaces the whole set, whatever was there");
        }

        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBe(new Dictionary<string, string> { ["typography.scale"] = "small" });
        (await RowsAsync(visitor.User.Id)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_reset_that_meets_a_change_made_a_moment_before_still_resets()
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var (connection, transaction) = await OpenTransactionAsync();
        await using (connection)
        await using (transaction)
        {
            await ExecuteAsync(connection, transaction, """UPDATE administration.user_preferences SET settings = '{"appearance.density":"compact"}' WHERE user_id = @user AND NOT is_deleted""", ("user", visitor.User.Id));

            var pending = DeleteAsync(visitor);
            await WaitUntilARequestIsBlockedAsync();
            await transaction.CommitAsync(Ct);

            using var response = await pending;
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await SettingsOfAsync(await GetAsync(visitor))).ShouldBeEmpty();
        (await RowsAsync(visitor.User.Id)).ShouldAllBe(row => row.IsDeleted);
    }

    // --- what the platform does with it ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Creating_changing_and_resetting_reach_the_activity_log_without_anything_extra()
    {
        var visitor = await NewVisitorAsync();

        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var id = (await RowsAsync(visitor.User.Id)).Single().Id;
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"light","typography.scale":"large"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await DeleteAsync(visitor)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await platform.FlushOutboxesAsync();

        var log = await LogOfAsync(id);
        log.Select(entry => entry.Type).ShouldBe(["Create", "Update", "Delete"]);
        log.ShouldAllBe(entry => entry.Module == "Settings" && entry.Section == "Appearance" && entry.UserId == visitor.User.Id);
        log[0].Description.ShouldBe($"Created UserPreference 'user {visitor.User.Id}'");
        log[1].Old.ShouldNotBeNull().ShouldContain("dark");
        log[1].New.ShouldNotBeNull().ShouldContain("light");
    }

    // --- the front door ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Through_the_gateway_the_application_can_read_save_and_reset_its_choices()
    {
        var visitor = await NewVisitorAsync();

        using (var empty = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, Url))
        {
            (await empty.Content.ReadAsStringAsync(Ct)).ShouldBe("""{"settings":{}}""");
        }

        using (var saved = await visitor.ThroughTheGatewayAsync(HttpMethod.Put, Url, """{"settings":{"appearance.primary":"#00AA55"}}"""))
        {
            (await SettingsOfAsync(saved)).ShouldBe(new Dictionary<string, string> { ["appearance.primary"] = "#00aa55" });
        }

        using (var invalid = await visitor.ThroughTheGatewayAsync(HttpMethod.Put, Url, """{"settings":{"appearance.mode":"blue"}}"""))
        {
            ErrorKeys(await ProblemAsync(invalid, HttpStatusCode.BadRequest)).ShouldBe(["settings.appearance.mode"]);
        }

        using (var read = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, Url))
        {
            (await SettingsOfAsync(read)).ShouldBe(new Dictionary<string, string> { ["appearance.primary"] = "#00aa55" });
        }

        using (var reset = await visitor.ThroughTheGatewayAsync(HttpMethod.Delete, Url))
        {
            reset.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var after = await visitor.ThroughTheGatewayAsync(HttpMethod.Get, Url);
        (await SettingsOfAsync(after)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_session_that_has_ended_loses_access_to_the_choices_like_to_everything_else()
    {
        var visitor = await NewVisitorAsync();
        (await PutAsync(visitor, """{"settings":{"appearance.mode":"dark"}}""")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await visitor.Identity.LogoutAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Administration learns of the sign-out from Identity's change feed within a couple of seconds.
        var clock = Stopwatch.StartNew();
        HttpResponseMessage response;
        while (true)
        {
            response = await GetAsync(visitor);
            if (response.StatusCode == HttpStatusCode.Unauthorized || clock.Elapsed > TimeSpan.FromSeconds(5))
            {
                break;
            }

            response.Dispose();
            await Task.Delay(50, Ct);
        }

        using (response)
        {
            (await ProblemAsync(response, HttpStatusCode.Unauthorized)).StringProperty("code").ShouldBe("auth.session_revoked");
        }
    }
}
