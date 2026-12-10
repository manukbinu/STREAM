using System.Text;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// <c>GET</c> and <c>PUT /api/v1/settings/login-page</c>, and what anybody sees of it in <c>GET /api/v1/public/branding</c>: who may, what the words and colours may be, what a save replaces,
/// the one row the whole organization has, and what a person who has not signed in is told. The sign-in page is one for the whole test database, so every test here puts it back to nothing.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class LoginPageTests(PlatformFixture platform)
{
    private const string Url = SettingsKit.LoginPageUrl;

    private static string Page(
        string? headline = null,
        string? message = null,
        string? accentColor = null,
        string? backgroundColor = null,
        long? logoAssetId = null,
        long? backgroundAssetId = null) =>
        JsonSerializer.Serialize(new { headline, message, accentColor, backgroundColor, logoAssetId, backgroundAssetId });

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Ct));
            return await response.ReadJsonAsync();
        }
    }

    private async Task<JsonElement> BrandingAsync()
    {
        using var client = platform.Administration.CreateClient();
        return await ReadAsync(await client.GetAsync(SettingsKit.BrandingUrl, Ct));
    }

    private static string? Text(JsonElement element, string name) => element.GetProperty(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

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
            request.Content = new StringContent(Page("Hello"), Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, Ct);

        await response.ProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    public async Task A_person_with_no_permission_for_the_page_is_refused_even_with_every_other_permission_of_the_module(string verb)
    {
        var person = await AdminPerson.CreateAsync(platform, PermissionCodes.Settings.OrganizationDefaults.View, PermissionCodes.Settings.OrganizationDefaults.Edit);

        using var response = verb == "GET" ? await person.GetAsync(Url) : await person.PutAsync(Url, Page("Hello"));

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
    }

    [Fact]
    public async Task To_read_is_not_to_change_and_to_change_is_not_to_read()
    {
        var reader = await AdminPerson.CreateAsync(platform, PermissionCodes.Settings.LoginPage.View);
        var writer = await AdminPerson.CreateAsync(platform, PermissionCodes.Settings.LoginPage.Edit);

        try
        {
            (await reader.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.OK);
            using (var refused = await reader.PutAsync(Url, Page("Hello")))
            {
                await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
            }

            (await writer.PutAsync(Url, Page("Hello"))).StatusCode.ShouldBe(HttpStatusCode.OK);
            using var cannotRead = await writer.GetAsync(Url);
            await cannotRead.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task While_a_password_change_is_still_required_nothing_is_allowed_whatever_the_permission()
    {
        var administrator = (await SettingsKit.AdministratorAsync(platform)).MustChangePassword();

        using var response = await administrator.GetAsync(Url);

        await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.password_change_required");
    }

    // ---- reading and saving ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Before_anybody_has_said_anything_every_part_of_the_page_is_null_and_nothing_is_made_by_reading()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        await SettingsKit.ForgetLoginPageAsync();
        var rowsBefore = (await AdminDb.RowsAsync("SELECT count(*) FROM administration.login_page_settings"))[0][0];

        try
        {
            var page = await ReadAsync(await administrator.GetAsync(Url));

            page.PropertyNames().ShouldBe(["headline", "message", "accentColor", "backgroundColor", "logoAssetId", "backgroundAssetId", "logo", "background"]);
            page.EnumerateObject().ShouldAllBe(property => property.Value.ValueKind == JsonValueKind.Null);
            (await AdminDb.RowsAsync("SELECT count(*) FROM administration.login_page_settings"))[0][0].ShouldBe(rowsBefore, "reading does not create the row");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task What_is_saved_is_read_back_exactly_tidied_and_the_answer_to_the_save_is_the_same_page()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            var saved = await ReadAsync(await administrator.PutAsync(Url, Page("  Welcome back  ", "Planned maintenance on Sunday.\nSorry for the trouble.", "#1A73E8", "#F5F5F5")));
            var read = await ReadAsync(await administrator.GetAsync(Url));

            read.GetRawText().ShouldBe(saved.GetRawText());
            (Text(read, "headline"), Text(read, "message"), Text(read, "accentColor"), Text(read, "backgroundColor")).ShouldBe(
                ("Welcome back", "Planned maintenance on Sunday.\nSorry for the trouble.", "#1a73e8", "#f5f5f5"));
            read.GetProperty("logoAssetId").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task A_save_replaces_the_whole_page_so_what_is_left_out_is_cleared_and_blank_is_nothing()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await administrator.PutAsync(Url, Page("Welcome", "Hello", "#112233", "#445566"))).StatusCode.ShouldBe(HttpStatusCode.OK);

            var second = await ReadAsync(await administrator.PutAsync(Url, """{"headline":"Only this","message":"   "}"""));

            (Text(second, "headline"), Text(second, "message"), Text(second, "accentColor"), Text(second, "backgroundColor")).ShouldBe(("Only this", null, null, null));
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task Saving_the_same_page_again_writes_nothing_and_says_nothing_in_the_log()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await administrator.PutAsync(Url, Page("Welcome", "Hello", "#112233", "#445566"))).StatusCode.ShouldBe(HttpStatusCode.OK);
            var before = await AdminDb.RowsAsync("SELECT id, xmin::text, modified_at::text FROM administration.login_page_settings WHERE NOT is_deleted");

            var seen = await ActivityWatch.DuringAsync(platform, async () =>
            {
                (await administrator.PutAsync(Url, Page("  Welcome ", "Hello", "#112233", "#445566"))).StatusCode.ShouldBe(HttpStatusCode.OK);
                (await administrator.PutAsync(Url, Page("Welcome", "Hello", "#112233", "#445566"))).StatusCode.ShouldBe(HttpStatusCode.OK);
            });

            (await AdminDb.RowsAsync("SELECT id, xmin::text, modified_at::text FROM administration.login_page_settings WHERE NOT is_deleted")).ShouldBe(before);
            seen.ShouldBeEmpty();
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task Saving_nothing_before_anything_was_said_makes_no_row()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        await SettingsKit.ForgetLoginPageAsync();
        await AdminDb.ExecuteAsync("DELETE FROM administration.login_page_settings");

        try
        {
            (await administrator.PutAsync(Url, "{}")).StatusCode.ShouldBe(HttpStatusCode.OK);

            (await AdminDb.RowsAsync("SELECT count(*) FROM administration.login_page_settings"))[0][0].ShouldBe("0");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    // ---- refusing what is wrong ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_problem_is_reported_against_its_field_at_once_and_nothing_is_changed()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await administrator.PutAsync(Url, Page("Welcome"))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var response = await administrator.PutAsync(Url, Page(new string('h', 81), new string('m', 301), "red", "#12"));

            var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
            problem.FieldsOf().ShouldBe(["accentColor", "backgroundColor", "headline", "message"]);
            problem.FieldErrors("headline").ShouldBe(["The headline can have at most 80 characters."]);
            problem.FieldErrors("message").ShouldBe(["The message can have at most 300 characters."]);
            problem.FieldErrors("accentColor").ShouldBe(["Use a colour written as # and six hexadecimal digits, for example #1a73e8."]);

            Text(await ReadAsync(await administrator.GetAsync(Url)), "headline").ShouldBe("Welcome");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task The_limits_are_eighty_and_three_hundred_characters_and_a_headline_is_one_line()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await administrator.PutAsync(Url, Page(new string('h', 80), new string('m', 300)))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var broken = await administrator.PutAsync(Url, Page("two\nlines"));
            (await broken.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("headline").ShouldBe(["The headline can use letters, digits, spaces and punctuation only."]);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Theory]
    [InlineData("""{"headline":5}""")]
    [InlineData("""{"accentColor":{"a":1}}""")]
    [InlineData("""{"logoAssetId":"seven"}""")]
    [InlineData("""{"backgroundAssetId":1.5}""")]
    [InlineData("[1,2]")]
    [InlineData("not json at all")]
    [InlineData("")]
    public async Task A_body_that_is_not_the_agreed_shape_is_a_400_in_the_standard_form_with_nothing_of_the_framework_in_it(string body)
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        using var response = await administrator.PutAsync(Url, body);

        (await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).GetProperty("errors").EnumerateObject().ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_picture_that_is_not_the_pages_cannot_be_named_it_is_a_400_against_its_field()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            using var response = await administrator.PutAsync(Url, Page("Welcome", logoAssetId: 987654321, backgroundAssetId: 1));

            var problem = await response.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
            problem.FieldsOf().ShouldBe(["backgroundAssetId", "logoAssetId"]);
            problem.FieldErrors("logoAssetId").ShouldBe(["This image is not on the page. Upload the image again."]);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    // ---- the one row -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_database_lets_one_live_row_exist_for_the_whole_organization()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await administrator.PutAsync(Url, Page("Welcome"))).StatusCode.ShouldBe(HttpStatusCode.OK);

            var exception = await Should.ThrowAsync<PostgresException>(() =>
                AdminDb.ExecuteAsync("INSERT INTO administration.login_page_settings (id, headline, created_by, created_at) VALUES (nextval('administration.id_hilo'), 'A second page', 1, now())"));

            exception.SqlState.ShouldBe("23505");
            exception.ConstraintName.ShouldBe("ux_login_page_settings_one_live_row");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task Two_first_saves_that_collide_on_the_new_row_both_succeed_and_leave_one_page_the_later_saved_one()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        await SettingsKit.ForgetLoginPageAsync();
        await AdminDb.ExecuteAsync("DELETE FROM administration.login_page_settings");

        try
        {
            var (connection, transaction) = await AdminDb.OpenTransactionAsync();
            await using (connection)
            await using (transaction)
            {
                // The other administrator has made the one row of the page and has not committed: this request cannot see it, and will try to make it too.
                await AdminDb.ExecuteAsync(connection, transaction, "INSERT INTO administration.login_page_settings (id, headline, created_by, created_at) VALUES (nextval('administration.id_hilo'), 'Theirs', 1, now())");

                var pending = administrator.PutAsync(Url, Page("Mine"));
                await AdminDb.WaitUntilARequestIsBlockedAsync();
                await transaction.CommitAsync(Ct);

                Text(await ReadAsync(await pending), "headline").ShouldBe("Mine");
            }

            (await AdminDb.RowsAsync("SELECT count(*) FROM administration.login_page_settings WHERE NOT is_deleted"))[0][0].ShouldBe("1");
            Text(await ReadAsync(await administrator.GetAsync(Url)), "headline").ShouldBe("Mine");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task The_row_is_stamped_by_the_platform_with_the_person_who_made_it_and_the_next_save_with_the_person_who_changed_it()
    {
        var first = await SettingsKit.AdministratorAsync(platform);
        var second = await SettingsKit.AdministratorAsync(platform);
        await SettingsKit.ForgetLoginPageAsync();
        await AdminDb.ExecuteAsync("DELETE FROM administration.login_page_settings");

        try
        {
            (await first.PutAsync(Url, Page("One"))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await second.PutAsync(Url, Page("Two"))).StatusCode.ShouldBe(HttpStatusCode.OK);

            var row = (await AdminDb.RowsAsync("SELECT created_by, modified_by FROM administration.login_page_settings WHERE NOT is_deleted"))[0];
            row.ShouldBe([first.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture), second.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    // ---- what a person who has not signed in is told -------------------------------------------------------------------------------------

    [Fact]
    public async Task Anybody_sees_what_the_organization_said_in_the_public_branding_and_a_minute_of_it_may_be_kept()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await administrator.PutAsync(Url, Page("Welcome to Acme", "Sign in with your work account.", "#1A73E8", "#101820"))).StatusCode.ShouldBe(HttpStatusCode.OK);

            using var client = platform.Administration.CreateClient();
            using var response = await client.GetAsync(SettingsKit.BrandingUrl, Ct);
            var branding = await response.ReadJsonAsync();

            response.Headers.GetValues("Cache-Control").ShouldBe(["public, max-age=60"]);
            var page = branding.GetProperty("loginPage");
            page.PropertyNames().ShouldBe(["headline", "message", "accentColor", "backgroundColor", "logoUrl", "backgroundUrl"]);
            (Text(page, "headline"), Text(page, "message"), Text(page, "accentColor"), Text(page, "backgroundColor")).ShouldBe(
                ("Welcome to Acme", "Sign in with your work account.", "#1a73e8", "#101820"));
            branding.GetProperty("logoUrl").ValueKind.ShouldBe(JsonValueKind.Null);
            branding.StringProperty("applicationName").ShouldBe("Company ERP");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    [Fact]
    public async Task What_is_taken_away_is_taken_away_from_the_public_branding_too()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);

        try
        {
            (await administrator.PutAsync(Url, Page("Welcome"))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await administrator.PutAsync(Url, "{}")).StatusCode.ShouldBe(HttpStatusCode.OK);

            var page = (await BrandingAsync()).GetProperty("loginPage");

            page.EnumerateObject().ShouldAllBe(property => property.Value.ValueKind == JsonValueKind.Null);
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
        }
    }

    // ---- the front door ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Through_the_gateway_an_administrator_reads_and_saves_the_page_and_anybody_reads_the_branding()
    {
        var administrator = await SettingsKit.AdministratorAsync(platform);
        using var client = platform.Gateway.CreateClient();

        async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? json = null)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", administrator.Token);
            if (json is not null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return await client.SendAsync(request, Ct);
        }

        try
        {
            Text(await ReadAsync(await SendAsync(HttpMethod.Put, Url, Page("Through the gateway"))), "headline").ShouldBe("Through the gateway");
            Text(await ReadAsync(await SendAsync(HttpMethod.Get, Url)), "headline").ShouldBe("Through the gateway");

            using var invalid = await SendAsync(HttpMethod.Put, Url, Page(new string('h', 81)));
            (await invalid.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed")).FieldsOf().ShouldBe(["headline"]);

            using var branding = await client.GetAsync(SettingsKit.BrandingUrl, Ct);
            Text((await ReadAsync(branding)).GetProperty("loginPage"), "headline").ShouldBe("Through the gateway");
        }
        finally
        {
            await SettingsKit.ForgetLoginPageAsync();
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
