using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Services.IntegrationTests.Support;
using static CompanyERP.Services.IntegrationTests.UsersTestKit;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Making, editing, switching on and off, resetting, deleting and restoring people through real HTTP: what each does, every refusal with its stable code, the sessions it ends,
/// and what it leaves in the activity log (never a password).
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class UsersWriteTests(PlatformFixture platform)
{
    private IServiceProvider Identity => platform.Identity.Services;

    // --- creating ----------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Creating_answers_201_with_the_person_and_where_to_find_them_and_they_start_with_nothing_and_must_choose_a_password()
    {
        var admin = await AdministratorAsync(platform);
        var username = NewName();

        using var response = await admin.IdentityPostAsync(Users, new { username = $"  {username}  ", displayName = "  Ada Lovelace  ", email = $"  {username}@Example.test  ", password = GoodPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var person = await response.ReadJsonAsync();
        response.Headers.Location!.ToString().ShouldEndWith($"/api/v1/administration/users/{IdOf(person)}");
        person.StringProperty("username").ShouldBe(username);
        person.StringProperty("displayName").ShouldBe("Ada Lovelace");
        person.StringProperty("email").ShouldBe($"{username}@Example.test");
        person.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        person.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
        person.GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue("whatever was typed, the person chooses their own");
        person.GetProperty("hasAllCompaniesAccess").GetBoolean().ShouldBeFalse();
        person.GetProperty("roles").GetArrayLength().ShouldBe(0);
        VersionOf(person).ShouldBeGreaterThan(0);

        using var read = await admin.IdentityGetAsync(response.Headers.Location.ToString());
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_new_person_signs_in_with_the_password_they_were_given_and_may_do_nothing_but_change_it()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin, password: "the-given-password-1");
        var visitor = await SignInAsync(platform, person, "the-given-password-1");

        using (var me = await visitor.IdentityGetAsync("/api/v1/me"))
        {
            me.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await me.ReadJsonAsync()).GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        }

        using (var blocked = await visitor.IdentityGetAsync("/api/v1/me/navigation"))
        {
            blocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CodeAsync(blocked)).ShouldBe("auth.password_change_required");
        }

        using var change = await visitor.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = "the-given-password-1", newPassword = "the-chosen-password-2" });
        change.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var open = await visitor.IdentityGetAsync("/api/v1/me/navigation");
        open.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_email_is_optional_and_a_blank_one_is_none()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityPostAsync(Users, new { username = NewName(), displayName = "No Email", email = "   ", password = GoodPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await response.ReadJsonAsync()).GetProperty("email").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_username_that_is_taken_is_a_409_on_the_username_field_whatever_its_case()
    {
        var admin = await AdministratorAsync(platform);
        var first = await CreateUserAsync(admin);
        var username = first.StringProperty("username")!;

        foreach (var attempt in new[] { username, username.ToUpperInvariant(), $"  {username}  " })
        {
            using var response = await admin.IdentityPostAsync(Users, new { username = attempt, displayName = "Copy", password = GoodPassword });
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict, attempt);
            (await CodeAsync(response)).ShouldBe("user.username_taken");
            (await FieldsAsync(response)).ShouldBe(["username"]);
        }
    }

    [Fact]
    public async Task An_email_address_another_person_has_is_a_409_on_the_email_field_whatever_its_case()
    {
        var admin = await AdministratorAsync(platform);
        var email = $"{NewName()}@example.test";
        await CreateUserAsync(admin, email: email);

        using var response = await admin.IdentityPostAsync(Users, new { username = NewName(), displayName = "Copy", email = email.ToUpperInvariant(), password = GoodPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("user.email_in_use");
        (await FieldsAsync(response)).ShouldBe(["email"]);
    }

    [Fact]
    public async Task A_username_that_is_another_persons_email_and_an_email_that_is_another_persons_username_are_refused_because_the_sign_in_box_takes_either()
    {
        var admin = await AdministratorAsync(platform);
        var other = await CreateUserAsync(admin);
        var theirEmail = other.StringProperty("email")!;

        using var asUsername = await admin.IdentityPostAsync(Users, new { username = theirEmail, displayName = "Mimic", password = GoodPassword });
        asUsername.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(asUsername)).ShouldBe("user.username_taken");

        // A username may look like an address; nobody may then have that address as their email.
        var addressLike = $"{NewName()}@example.test";
        await CreateUserAsync(admin, addressLike, email: $"{NewName()}@example.test");

        using var asEmail = await admin.IdentityPostAsync(Users, new { username = NewName(), displayName = "Mimic", email = addressLike.ToUpperInvariant(), password = GoodPassword });
        asEmail.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(asEmail)).ShouldBe("user.email_in_use");
    }

    [Fact]
    public async Task The_name_of_a_person_who_was_deleted_can_be_used_again()
    {
        var admin = await AdministratorAsync(platform);
        var first = await CreateUserAsync(admin);
        (await admin.IdentityDeleteAsync(Url(IdOf(first)))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var again = await CreateUserAsync(admin, first.StringProperty("username"), email: first.StringProperty("email"));

        IdOf(again).ShouldNotBe(IdOf(first));
    }

    [Fact]
    public async Task The_system_identitys_name_is_taken()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityPostAsync(Users, new { username = "System", displayName = "Impostor", password = GoodPassword });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("user.username_taken");
    }

    [Fact]
    public async Task Every_field_rule_is_a_400_with_the_messages_on_the_name_of_the_field()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityPostAsync(Users, new { username = "", displayName = " ", email = "not an address", password = "short" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeAsync(response)).ShouldBe("validation_failed");
        (await FieldsAsync(response)).ShouldBe(["displayName", "email", "password", "username"]);
    }

    [Fact]
    public async Task The_password_policy_speaks_in_its_own_words_on_the_password_field()
    {
        var admin = await AdministratorAsync(platform);
        var username = NewName();

        using var tooShort = await admin.IdentityPostAsync(Users, new { username, displayName = "x", password = "short" });
        (await tooShort.ReadJsonAsync()).GetProperty("errors").GetProperty("password").EnumerateArray().Select(message => message.GetString()).ShouldContain("Use at least 10 characters.");

        using var theUsername = await admin.IdentityPostAsync(Users, new { username, displayName = "x", password = username });
        (await theUsername.ReadJsonAsync()).GetProperty("errors").GetProperty("password").EnumerateArray().Select(message => message.GetString()).ShouldContain("The password must not be the same as the username.");

        using var tooLong = await admin.IdentityPostAsync(Users, new { username, displayName = "x", password = new string('x', 129) });
        (await FieldsAsync(tooLong)).ShouldBe(["password"]);
    }

    [Fact]
    public async Task Nothing_is_created_when_the_request_is_refused()
    {
        var admin = await AdministratorAsync(platform);
        var username = NewName();

        using var response = await admin.IdentityPostAsync(Users, new { username, displayName = "x", password = "short" });
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var list = await admin.IdentityGetAsync($"{Users}?search={username}");
        (await list.ReadJsonAsync()).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_password_is_never_in_an_answer_an_error_or_the_log()
    {
        var admin = await AdministratorAsync(platform);
        const string secret = "Marker-Of-A-Secret-Password-8841";
        var username = NewName();

        using var created = await admin.IdentityPostAsync(Users, new { username, displayName = "Secret Keeper", password = secret });
        var createdText = await created.Content.ReadAsStringAsync(Ct);
        createdText.ShouldNotContain(secret);
        var id = IdOf(JsonDocument.Parse(createdText).RootElement);

        using var refused = await admin.IdentityPostAsync(Users, new { username, displayName = "Again", password = secret });
        (await refused.Content.ReadAsStringAsync(Ct)).ShouldNotContain(secret);

        const string reset = "Marker-Of-A-Reset-Password-1177";
        using var resetResponse = await admin.IdentityPostAsync(Url(id, "reset-password"), new { newPassword = reset });
        (await resetResponse.Content.ReadAsStringAsync(Ct)).ShouldNotContain(reset);

        using var weak = await admin.IdentityPostAsync(Url(id, "reset-password"), new { newPassword = "x" });
        (await weak.Content.ReadAsStringAsync(Ct)).ShouldNotContain("\"x\"", Case.Sensitive);

        var entries = await TestAccounts.ActivityOfAsync(platform, "User", id);
        entries.ShouldNotBeEmpty();
        JsonSerializer.Serialize(entries).ShouldNotContain(secret);
        JsonSerializer.Serialize(entries).ShouldNotContain(reset);
        JsonSerializer.Serialize(entries).ShouldNotContain("PBKDF2", Case.Insensitive);
        JsonSerializer.Serialize(entries).ShouldNotContain("AQAAAA", Case.Sensitive, "the start of every hash this platform makes");
    }

    [Fact]
    public async Task A_body_that_is_not_a_person_at_all_is_a_400_not_a_500()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityAsync(HttpMethod.Post, Users, body: "this is not an object");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeAsync(response)).ShouldBe("validation_failed");
    }

    // --- editing ------------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Saving_changes_the_name_and_email_keeps_the_username_and_moves_the_version()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);
        var newEmail = $"{NewName()}@example.test";

        using var response = await admin.IdentityPutAsync(Url(IdOf(person)), new { username = "someone-else", displayName = "  Grace Hopper  ", email = $"  {newEmail} ", version = VersionOf(person) });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var saved = await response.ReadJsonAsync();
        saved.StringProperty("displayName").ShouldBe("Grace Hopper");
        saved.StringProperty("email").ShouldBe(newEmail);
        saved.StringProperty("username").ShouldBe(person.StringProperty("username"), "the username never changes");
        VersionOf(saved).ShouldNotBe(VersionOf(person));
        saved.GetProperty("modifiedAt").ValueKind.ShouldBe(JsonValueKind.String);
    }

    [Fact]
    public async Task The_email_can_be_taken_away_with_a_blank_one()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);

        using var response = await admin.IdentityPutAsync(Url(IdOf(person)), new { displayName = "Same", email = "", version = VersionOf(person) });

        (await response.ReadJsonAsync()).GetProperty("email").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Saving_over_a_version_that_is_not_the_current_one_is_a_409_and_changes_nothing()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);
        var id = IdOf(person);

        using (var first = await admin.IdentityPutAsync(Url(id), new { displayName = "First", version = VersionOf(person) }))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var stale = await admin.IdentityPutAsync(Url(id), new { displayName = "Second", version = VersionOf(person) });

        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(stale)).ShouldBe("conflict.stale_record");
        using var current = await admin.IdentityGetAsync(Url(id));
        (await current.ReadJsonAsync()).StringProperty("displayName").ShouldBe("First");
    }

    [Fact]
    public async Task A_save_that_changes_nothing_is_judged_by_its_version_just_the_same()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);
        var id = IdOf(person);
        (await admin.IdentityPostAsync(Url(id, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var stale = await admin.IdentityPutAsync(Url(id), new { displayName = person.StringProperty("displayName"), email = person.StringProperty("email"), version = VersionOf(person) });

        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(stale)).ShouldBe("conflict.stale_record");
    }

    [Fact]
    public async Task Saving_without_a_version_is_a_400_on_the_version_field_and_an_invented_version_is_stale()
    {
        var admin = await AdministratorAsync(platform);
        var id = IdOf(await CreateUserAsync(admin));

        using var missing = await admin.IdentityPutAsync(Url(id), new { displayName = "x" });
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(missing)).ShouldBe(["version"]);

        foreach (var invented in new long[] { -1, 0, 1L << 40, long.MaxValue })
        {
            using var response = await admin.IdentityPutAsync(Url(id), new { displayName = "x", version = invented });
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict, invented.ToString(CultureInfo.InvariantCulture));
            (await CodeAsync(response)).ShouldBe("conflict.stale_record");
        }
    }

    [Fact]
    public async Task An_email_address_that_another_person_has_cannot_be_taken_by_an_edit_but_ones_own_can_be_sent_again()
    {
        var admin = await AdministratorAsync(platform);
        var first = await CreateUserAsync(admin);
        var second = await CreateUserAsync(admin);

        using var taken = await admin.IdentityPutAsync(Url(IdOf(second)), new { displayName = "Second", email = first.StringProperty("email")!.ToUpperInvariant(), version = VersionOf(second) });
        taken.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(taken)).ShouldBe("user.email_in_use");
        (await FieldsAsync(taken)).ShouldBe(["email"]);

        using var own = await admin.IdentityPutAsync(Url(IdOf(second)), new { displayName = "Second", email = second.StringProperty("email")!.ToUpperInvariant(), version = VersionOf(second) });
        own.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_invalid_field_is_a_400_before_the_version_is_looked_at()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);

        using var response = await admin.IdentityPutAsync(Url(IdOf(person)), new { displayName = "", email = "nope", version = 1 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(response)).ShouldBe(["displayName", "email"]);
    }

    // --- switching on and off ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Switching_a_person_off_and_on_answers_with_the_person_and_is_safe_to_repeat()
    {
        var admin = await AdministratorAsync(platform);
        var id = IdOf(await CreateUserAsync(admin));

        for (var repeat = 0; repeat < 2; repeat++)
        {
            using var off = await admin.IdentityPostAsync(Url(id, "deactivate"));
            off.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await off.ReadJsonAsync()).GetProperty("isActive").GetBoolean().ShouldBeFalse();
        }

        for (var repeat = 0; repeat < 2; repeat++)
        {
            using var on = await admin.IdentityPostAsync(Url(id, "activate"));
            on.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await on.ReadJsonAsync()).GetProperty("isActive").GetBoolean().ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Switching_a_person_off_ends_every_session_they_have_and_they_cannot_sign_in_again_until_they_are_switched_on()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);
        var phone = await SignInAsync(platform, person);
        var laptop = await SignInAsync(platform, person);
        (await phone.IdentityGetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await laptop.IdentityGetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await admin.IdentityPostAsync(Url(IdOf(person), "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);

        foreach (var session in new[] { phone, laptop })
        {
            using var refused = await session.IdentityGetAsync("/api/v1/me");
            refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(refused)).ShouldBe("auth.account_inactive");

            using var refresh = await session.Identity.RefreshAsync();
            refresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, "the session is over: the refresh cookie no longer renews it");
        }

        using var login = await new AuthClient(platform.Identity.CreateClient()).LoginAsync(person.StringProperty("username")!, GoodPassword);
        login.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeAsync(login)).ShouldBe("auth.invalid_credentials");

        (await admin.IdentityPostAsync(Url(IdOf(person), "activate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SignInAsync(platform, person)).AccessToken.ShouldNotBeNullOrEmpty("switched on, they can sign in again");
    }

    [Fact]
    public async Task Switching_a_person_off_stops_their_token_in_the_other_services_within_seconds()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);
        var visitor = await SignInAsync(platform, person);
        (await visitor.AtAdministrationAsync(HttpMethod.Get, "/api/v1/test-probe/signed-in")).StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a new person may only change their password first");
        using (var change = await visitor.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = GoodPassword, newPassword = "a-password-they-chose-9" }))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await UntilAsync(() => visitor.AtAdministrationAsync(HttpMethod.Get, "/api/v1/test-probe/signed-in"), HttpStatusCode.OK);

        (await admin.IdentityPostAsync(Url(IdOf(person), "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var refused = await UntilAsync(() => visitor.AtAdministrationAsync(HttpMethod.Get, "/api/v1/test-probe/signed-in"), HttpStatusCode.Unauthorized);
        (await CodeAsync(refused)).ShouldBe("auth.account_inactive");
    }

    /// <summary>Asks again until the answer is the one expected; the services learn of a change within seconds.</summary>
    private static async Task<HttpResponseMessage> UntilAsync(Func<Task<HttpResponseMessage>> call, HttpStatusCode expected)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        HttpResponseMessage response;
        while (true)
        {
            response = await call();
            if (response.StatusCode == expected || clock.Elapsed > TimeSpan.FromSeconds(8))
            {
                break;
            }

            response.Dispose();
            await Task.Delay(50, Ct);
        }

        response.StatusCode.ShouldBe(expected, $"after waiting {clock.Elapsed.TotalSeconds:0.0} s");
        return response;
    }

    [Fact]
    public async Task Nobody_switches_off_themselves_but_switching_oneself_on_is_harmless()
    {
        var admin = await AdministratorAsync(platform);

        using var refused = await admin.IdentityPostAsync(Url(admin.User.Id, "deactivate"));
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(refused)).ShouldBe("user.cannot_change_self");

        (await admin.IdentityPostAsync(Url(admin.User.Id, "activate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityGetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK, "still signed in");
    }

    // --- resetting the password ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_reset_sets_the_password_demands_a_new_one_ends_a_lockout_and_ends_every_session()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin, password: "the-first-password-1");
        var id = IdOf(person);
        var session = await SignInAsync(platform, person, "the-first-password-1");
        using (var change = await session.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = "the-first-password-1", newPassword = "the-chosen-password-2" }))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await new AuthClient(platform.Identity.CreateClient()).LoginAsync(person.StringProperty("username")!, "not-the-password-" + attempt);
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using (var locked = await admin.IdentityGetAsync(Url(id)))
        {
            (await locked.ReadJsonAsync()).GetProperty("isLockedOut").GetBoolean().ShouldBeTrue();
        }

        using var response = await admin.IdentityPostAsync(Url(id, "reset-password"), new { newPassword = "the-reset-password-3" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var after = await response.ReadJsonAsync();
        after.GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        after.GetProperty("isLockedOut").GetBoolean().ShouldBeFalse();

        using (var ended = await session.IdentityGetAsync("/api/v1/me"))
        {
            ended.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await CodeAsync(ended)).ShouldBe("auth.session_revoked");
        }

        using (var old = await new AuthClient(platform.Identity.CreateClient()).LoginAsync(person.StringProperty("username")!, "the-chosen-password-2"))
        {
            old.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var again = await SignInAsync(platform, person, "the-reset-password-3");
        using var me = await again.IdentityGetAsync("/api/v1/me");
        (await me.ReadJsonAsync()).GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_reset_checks_the_new_password_against_the_policy_and_the_persons_own_username()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);
        var id = IdOf(person);

        using var weak = await admin.IdentityPostAsync(Url(id, "reset-password"), new { newPassword = "short" });
        weak.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await FieldsAsync(weak)).ShouldBe(["newPassword"]);

        using var theirName = await admin.IdentityPostAsync(Url(id, "reset-password"), new { newPassword = person.StringProperty("username") });
        theirName.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeAsync(theirName)).ShouldBe("auth.password_unacceptable");
        (await FieldsAsync(theirName)).ShouldBe(["newPassword"]);

        (await SignInAsync(platform, person)).AccessToken.ShouldNotBeNullOrEmpty("a refused reset changes nothing: the old password still works");
    }

    [Fact]
    public async Task Nobody_resets_their_own_password_that_way_they_change_it_with_the_old_one()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityPostAsync(Url(admin.User.Id, "reset-password"), new { newPassword = "a-password-nobody-knows-1" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("user.cannot_change_self");
        (await admin.IdentityGetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // --- deleting and restoring ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Deleting_answers_204_ends_every_session_hides_the_person_and_frees_their_name()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin);
        var session = await SignInAsync(platform, person);
        var id = IdOf(person);

        using (var deleted = await admin.IdentityDeleteAsync(Url(id)))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using (var refused = await session.IdentityGetAsync("/api/v1/me"))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using (var list = await admin.IdentityGetAsync($"{Users}?search={person.StringProperty("username")}"))
        {
            (await list.ReadJsonAsync()).GetProperty("items").GetArrayLength().ShouldBe(0);
        }

        using (var bin = await admin.IdentityGetAsync($"{Users}?search={person.StringProperty("username")}&status=deleted"))
        {
            (await bin.ReadJsonAsync()).GetProperty("items").EnumerateArray().Single().GetProperty("isDeleted").GetBoolean().ShouldBeTrue();
        }

        using (var login = await new AuthClient(platform.Identity.CreateClient()).LoginAsync(person.StringProperty("username")!, GoodPassword))
        {
            login.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var again = await admin.IdentityDeleteAsync(Url(id));
        again.StatusCode.ShouldBe(HttpStatusCode.NotFound, "there is nobody left to delete");
    }

    [Fact]
    public async Task Nobody_deletes_themselves()
    {
        var admin = await AdministratorAsync(platform);

        using var response = await admin.IdentityDeleteAsync(Url(admin.User.Id));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("user.cannot_change_self");
        (await admin.IdentityGetAsync("/api/v1/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Restoring_brings_the_person_back_as_they_were_roles_included_and_is_safe_to_repeat()
    {
        var admin = await AdministratorAsync(platform);
        var role = await TestAccounts.CreateRoleAsync(Identity);
        var person = await CreateUserAsync(admin, displayName: "Before");
        await TestAccounts.AssignRoleAsync(Identity, IdOf(person), role);
        var id = IdOf(person);
        (await admin.IdentityPostAsync(Url(id, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityDeleteAsync(Url(id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        for (var repeat = 0; repeat < 2; repeat++)
        {
            using var restored = await admin.IdentityPostAsync(Url(id, "restore"));
            restored.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await restored.ReadJsonAsync();
            body.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
            body.GetProperty("isActive").GetBoolean().ShouldBeFalse("as they were: switched off");
            body.StringProperty("displayName").ShouldBe("Before");
            body.GetProperty("roles").GetArrayLength().ShouldBe(1);
        }
    }

    [Fact]
    public async Task A_person_whose_username_or_email_was_taken_meanwhile_cannot_be_restored()
    {
        var admin = await AdministratorAsync(platform);
        var byName = await CreateUserAsync(admin);
        var byMail = await CreateUserAsync(admin);
        (await admin.IdentityDeleteAsync(Url(IdOf(byName)))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.IdentityDeleteAsync(Url(IdOf(byMail)))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await CreateUserAsync(admin, byName.StringProperty("username"), email: $"{NewName()}@example.test");
        await CreateUserAsync(admin, null, email: byMail.StringProperty("email"));

        using var name = await admin.IdentityPostAsync(Url(IdOf(byName), "restore"));
        name.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(name)).ShouldBe("user.username_taken");

        using var mail = await admin.IdentityPostAsync(Url(IdOf(byMail), "restore"));
        mail.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(mail)).ShouldBe("user.email_in_use");
    }

    // --- the system identity ----------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_system_identity_cannot_be_changed_in_any_way()
    {
        var admin = await AdministratorAsync(platform);

        foreach (var send in new Func<Task<HttpResponseMessage>>[]
        {
            () => admin.IdentityPutAsync(Url(1), new { displayName = "Renamed", version = 1 }),
            () => admin.IdentityPostAsync(Url(1, "activate")),
            () => admin.IdentityPostAsync(Url(1, "deactivate")),
            () => admin.IdentityPostAsync(Url(1, "reset-password"), new { newPassword = "a-password-for-the-system-1" }),
            () => admin.IdentityDeleteAsync(Url(1)),
            () => admin.IdentityPostAsync(Url(1, "restore")),
            () => admin.IdentityPutAsync(Url(1, "access"), new { version = 1, roleIds = Array.Empty<long>(), companies = Array.Empty<object>() }),
        })
        {
            using var response = await send();
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeAsync(response)).ShouldBe("user.system_immutable");
        }

        using var read = await admin.IdentityGetAsync(Url(1));
        var system = await read.ReadJsonAsync();
        system.GetProperty("isActive").GetBoolean().ShouldBeFalse();
        system.GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
        system.StringProperty("username").ShouldBe("system");
    }

    [Fact]
    public async Task A_person_who_does_not_exist_is_a_404_for_every_change()
    {
        var admin = await AdministratorAsync(platform);

        foreach (var send in new Func<Task<HttpResponseMessage>>[]
        {
            () => admin.IdentityPutAsync(Url(long.MaxValue), new { displayName = "x", version = 1 }),
            () => admin.IdentityPostAsync(Url(long.MaxValue, "activate")),
            () => admin.IdentityPostAsync(Url(long.MaxValue, "deactivate")),
            () => admin.IdentityPostAsync(Url(long.MaxValue, "reset-password"), new { newPassword = "a-password-for-nobody-1" }),
            () => admin.IdentityDeleteAsync(Url(long.MaxValue)),
            () => admin.IdentityPostAsync(Url(long.MaxValue, "restore")),
            () => admin.IdentityGetAsync(Url(long.MaxValue, "access")),
            () => admin.IdentityPutAsync(Url(long.MaxValue, "access"), new { version = 1, roleIds = Array.Empty<long>(), companies = Array.Empty<object>() }),
        })
        {
            using var response = await send();
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await CodeAsync(response)).ShouldBe("user.not_found");
        }
    }

    // --- the record of it ---------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Each_action_is_one_entry_in_the_activity_log_attributed_to_the_person_who_did_it()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin, displayName: "Logged");
        var id = IdOf(person);

        (await admin.IdentityPutAsync(Url(id), new { displayName = "Logged again", email = person.StringProperty("email"), version = VersionOf(person) })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityPostAsync(Url(id, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityPostAsync(Url(id, "deactivate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityPostAsync(Url(id, "activate"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityPostAsync(Url(id, "reset-password"), new { newPassword = "the-reset-password-4" })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.IdentityDeleteAsync(Url(id))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.IdentityPostAsync(Url(id, "restore"))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var entries = await TestAccounts.ActivityOfAsync(platform, "User", id);

        entries.Select(entry => entry.Type).ShouldBe(
        [
            ActivityTypes.Create,
            ActivityTypes.Update,
            ActivityTypes.ChangeUserStatus,
            ActivityTypes.ChangeUserStatus,
            ActivityTypes.ResetPassword,
            ActivityTypes.Delete,
            ActivityTypes.Restore,
        ]);
        entries.ShouldAllBe(entry => entry.UserId == admin.User.Id);

        entries[1].Old!.Value.GetProperty("displayName").GetString().ShouldBe("Logged");
        entries[1].New!.Value.GetProperty("displayName").GetString().ShouldBe("Logged again");
        entries[2].Description.ShouldContain("Deactivated user");
        entries[2].New!.Value.GetProperty("isActive").GetBoolean().ShouldBeFalse();
        entries[3].New!.Value.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        entries[4].Description.ShouldContain("reset the password");
    }

    // --- another service learns of it ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_reset_ends_the_token_in_the_other_services_too_within_seconds()
    {
        var admin = await AdministratorAsync(platform);
        var person = await CreateUserAsync(admin, password: "the-given-password-1");
        var visitor = await SignInAsync(platform, person, "the-given-password-1");
        using (var change = await visitor.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = "the-given-password-1", newPassword = "the-chosen-password-5" }))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await UntilAsync(() => visitor.AtAdministrationAsync(HttpMethod.Get, "/api/v1/test-probe/signed-in"), HttpStatusCode.OK);

        (await admin.IdentityPostAsync(Url(IdOf(person), "reset-password"), new { newPassword = "the-reset-password-6" })).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var refused = await UntilAsync(() => visitor.AtAdministrationAsync(HttpMethod.Get, "/api/v1/test-probe/signed-in"), HttpStatusCode.Unauthorized);
        (await CodeAsync(refused)).ShouldBe("auth.session_revoked");
    }
}
