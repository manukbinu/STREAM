using System.Text.Json;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.DbMigrator;
using CompanyERP.Identity.Domain.Users;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.SharedKernel.Results;
using CompanyERP.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The command that makes a person to sign in as (<c>create-user</c> of the DbMigrator), on the real test database: first what it does to
/// the database and whether the person can then really sign in through HTTP, then the command itself, with its arguments, its guard and its output.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class CreateUserCommandTests(PlatformFixture platform)
{
    private const string Password = "a-good-password-for-the-command-1";

    private IServiceProvider Identity => platform.Identity.Services;

    private static string NewName() => $"cu-{Guid.NewGuid():N}";

    private Task<Result<NewUserOutcome>> CreateAsync(NewUserRequest request) => IdentityDatabase.CreateUserAsync(Identity, request, Ct);

    private AuthClient NewClient() => new(platform.Identity.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false }));

    private async Task<(AuthClient Client, HttpResponseMessage Response)> LoginAsync(string usernameOrEmail, string password)
    {
        var client = NewClient();
        return (client, await client.LoginAsync(usernameOrEmail, password));
    }

    private async Task<AuthClient> SignedInAsync(string username, string password)
    {
        var (client, response) = await LoginAsync(username, password);
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        }

        return client;
    }

    private Task<T> ReadAsync<T>(Func<IdentityDbContext, Task<T>> query) => TestAccounts.ReadAsync(Identity, query);

    private static async Task<string?> CodeAsync(HttpResponseMessage response) => (await response.ReadJsonAsync()).StringProperty("code");

    // --- making a person -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_person_made_by_the_command_signs_in_with_the_password_it_was_given()
    {
        var username = NewName();

        var result = await CreateAsync(new NewUserRequest(username, Password));

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(NewUserOutcome.Created);

        var (_, response) = await LoginAsync(username, Password);
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var user = (await response.ReadJsonAsync()).GetProperty("user");
            user.StringProperty("username").ShouldBe(username);
            user.StringProperty("displayName").ShouldBe(username, "the display name is the username unless one is given");
            user.GetProperty("mustChangePassword").GetBoolean().ShouldBeFalse();
        }

        (await LoginAsync(username, Password + "x")).Response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_display_name_and_the_email_are_kept_and_the_email_signs_in_too()
    {
        var username = NewName();
        var email = $"{username}@example.test";

        (await CreateAsync(new NewUserRequest(username, Password, DisplayName: "  Ada Lovelace  ", Email: email))).IsSuccess.ShouldBeTrue();

        var (_, response) = await LoginAsync(email.ToUpperInvariant(), Password);
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var user = (await response.ReadJsonAsync()).GetProperty("user");
            user.StringProperty("displayName").ShouldBe("Ada Lovelace");
            user.StringProperty("email").ShouldBe(email);
        }
    }

    [Fact]
    public async Task With_must_change_password_the_person_signs_in_but_may_do_nothing_but_change_it()
    {
        var username = NewName();
        (await CreateAsync(new NewUserRequest(username, Password, MustChangePassword: true, RoleCodes: ["system-administrator"]))).IsSuccess.ShouldBeTrue();

        var client = await SignedInAsync(username, Password);

        using (var me = await client.GetAsync("/api/v1/me"))
        {
            me.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await me.ReadJsonAsync()).GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        }

        foreach (var path in new[] { "/api/v1/me/permissions", "/api/v1/me/navigation" })
        {
            using var blocked = await client.GetAsync(path);
            blocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);
            (await CodeAsync(blocked)).ShouldBe("auth.password_change_required");
        }

        using (var change = await client.PostAsync("/api/v1/auth/change-password", new { currentPassword = Password, newPassword = "the-password-they-chose-1" }))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var open = await client.GetAsync("/api/v1/me/navigation");
        open.StatusCode.ShouldBe(HttpStatusCode.OK, "the flag is cleared by choosing a password");
    }

    [Fact]
    public async Task A_role_given_by_the_command_takes_effect_at_the_first_sign_in()
    {
        var username = NewName();
        (await CreateAsync(new NewUserRequest(username, Password, RoleCodes: ["system-administrator"]))).IsSuccess.ShouldBeTrue();

        var client = await SignedInAsync(username, Password);

        using var response = await client.GetAsync("/api/v1/me/permissions");
        var permissions = (await response.ReadJsonAsync()).GetProperty("permissions").EnumerateArray().Select(code => code.GetString()).ToList();
        permissions.ShouldContain("administration.basic.companies.company.view");
        permissions.ShouldContain("settings.organization-defaults.organization-defaults.edit");
    }

    [Fact]
    public async Task Without_a_role_the_person_holds_no_permission_at_all()
    {
        var username = NewName();
        (await CreateAsync(new NewUserRequest(username, Password))).IsSuccess.ShouldBeTrue();

        var client = await SignedInAsync(username, Password);

        using var response = await client.GetAsync("/api/v1/me/permissions");
        (await response.ReadJsonAsync()).GetProperty("permissions").GetArrayLength().ShouldBe(0);
    }

    // --- doing it again ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Doing_it_again_resets_the_password_the_flag_the_lockout_and_the_failed_count_and_switches_the_person_on()
    {
        var username = NewName();
        (await CreateAsync(new NewUserRequest(username, Password))).IsSuccess.ShouldBeTrue();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await LoginAsync(username, "wrong-password-" + attempt)).Response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var locked = await ReadAsync(db => db.Users.AsNoTracking().SingleAsync(user => user.Username == username, Ct));
        locked.LockoutEndAt.ShouldNotBeNull();
        await TestAccounts.DeactivateUserAsync(Identity, locked.Id);
        (await LoginAsync(username, Password)).Response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, "locked and switched off");

        var again = await CreateAsync(new NewUserRequest(username, "a-new-password-after-the-reset-2", MustChangePassword: true));

        again.Value.ShouldBe(NewUserOutcome.Updated);
        var after = await ReadAsync(db => db.Users.AsNoTracking().SingleAsync(user => user.Username == username, Ct));
        after.Id.ShouldBe(locked.Id, "the same person");
        after.IsActive.ShouldBeTrue();
        after.FailedLoginCount.ShouldBe(0);
        after.LockoutEndAt.ShouldBeNull();
        after.MustChangePassword.ShouldBeTrue();

        (await LoginAsync(username, Password)).Response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, "the old password is gone");
        var (_, response) = await LoginAsync(username, "a-new-password-after-the-reset-2");
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await response.ReadJsonAsync()).GetProperty("user").GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Doing_it_again_without_the_flag_clears_it()
    {
        var username = NewName();
        (await CreateAsync(new NewUserRequest(username, Password, MustChangePassword: true))).IsSuccess.ShouldBeTrue();

        (await CreateAsync(new NewUserRequest(username, Password))).Value.ShouldBe(NewUserOutcome.Updated);

        (await ReadAsync(db => db.Users.AsNoTracking().SingleAsync(user => user.Username == username, Ct))).MustChangePassword.ShouldBeFalse();
    }

    [Fact]
    public async Task The_same_name_in_another_case_is_the_same_person()
    {
        var username = NewName();
        (await CreateAsync(new NewUserRequest(username, Password))).Value.ShouldBe(NewUserOutcome.Created);

        (await CreateAsync(new NewUserRequest(username.ToUpperInvariant(), Password))).Value.ShouldBe(NewUserOutcome.Updated);

        var key = User.Normalize(username);
        (await ReadAsync(db => db.Users.CountAsync(user => user.NormalizedUsername == key, Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task What_was_not_given_the_second_time_is_left_as_it_was()
    {
        var username = NewName();
        var email = $"{username}@example.test";
        (await CreateAsync(new NewUserRequest(username, Password, DisplayName: "First Name", Email: email))).IsSuccess.ShouldBeTrue();

        (await CreateAsync(new NewUserRequest(username, Password))).IsSuccess.ShouldBeTrue();
        var kept = await ReadAsync(db => db.Users.AsNoTracking().SingleAsync(user => user.Username == username, Ct));
        kept.DisplayName.ShouldBe("First Name");
        kept.Email.ShouldBe(email);

        (await CreateAsync(new NewUserRequest(username, Password, DisplayName: "Second Name"))).IsSuccess.ShouldBeTrue();
        (await ReadAsync(db => db.Users.AsNoTracking().SingleAsync(user => user.Username == username, Ct))).DisplayName.ShouldBe("Second Name");
    }

    [Fact]
    public async Task Roles_are_added_and_never_taken_away_and_never_given_twice()
    {
        var username = NewName();
        var other = await TestAccounts.CreateRoleAsync(Identity);
        (await CreateAsync(new NewUserRequest(username, Password, RoleCodes: ["system-administrator"]))).IsSuccess.ShouldBeTrue();

        (await CreateAsync(new NewUserRequest(username, Password, RoleCodes: [other]))).IsSuccess.ShouldBeTrue();
        (await CreateAsync(new NewUserRequest(username, Password, RoleCodes: ["system-administrator", other, "system-administrator"]))).IsSuccess.ShouldBeTrue();
        (await CreateAsync(new NewUserRequest(username, Password))).IsSuccess.ShouldBeTrue();

        var held = await ReadAsync(db => (
            from user in db.Users
            join assignment in db.UserRoles on user.Id equals assignment.UserId
            join role in db.Roles on assignment.RoleId equals role.Id
            where user.Username == username
            select role.Code).ToListAsync(Ct));
        held.Order().ShouldBe(new[] { "system-administrator", other }.Order());
    }

    // --- refusing --------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("short", "Use at least 10 characters.")]
    [InlineData("", "Enter a password.")]
    [InlineData("          ", "Enter a password.")]
    public async Task A_password_the_policy_refuses_creates_nothing_and_says_why_in_the_policys_own_words(string password, string expected)
    {
        var username = NewName();

        var result = await CreateAsync(new NewUserRequest(username, password));

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("auth.password_unacceptable");
        result.Error.FieldErrors!.Values.Single().ShouldContain(expected);
        (await ReadAsync(db => db.Users.AnyAsync(user => user.Username == username, Ct))).ShouldBeFalse();
    }

    [Fact]
    public async Task A_password_that_is_the_username_or_too_long_is_refused_with_the_policys_words()
    {
        var username = NewName();

        var same = await CreateAsync(new NewUserRequest(username, username));
        same.Error.FieldErrors!.Values.Single().ShouldContain("The password must not be the same as the username.");

        var long128 = await CreateAsync(new NewUserRequest(username, new string('x', 129)));
        long128.Error.FieldErrors!.Values.Single().ShouldContain("Use at most 128 characters.");

        (await ReadAsync(db => db.Users.AnyAsync(user => user.Username == username, Ct))).ShouldBeFalse();
    }

    [Fact]
    public async Task A_refused_password_leaves_an_existing_person_as_they_were()
    {
        var username = NewName();
        (await CreateAsync(new NewUserRequest(username, Password))).IsSuccess.ShouldBeTrue();

        (await CreateAsync(new NewUserRequest(username, "short", MustChangePassword: true))).IsFailure.ShouldBeTrue();

        (await SignedInAsync(username, Password)).AccessToken.ShouldNotBeNull();
        (await ReadAsync(db => db.Users.AsNoTracking().SingleAsync(user => user.Username == username, Ct))).MustChangePassword.ShouldBeFalse();
    }

    [Fact]
    public async Task A_role_that_does_not_exist_creates_nothing_and_changes_nothing()
    {
        var username = NewName();

        var created = await CreateAsync(new NewUserRequest(username, Password, RoleCodes: ["system-administrator", "no-such-role"]));

        created.Error.Code.ShouldBe("role.not_found");
        created.Error.Message.ShouldContain("no-such-role");
        (await ReadAsync(db => db.Users.AnyAsync(user => user.Username == username, Ct))).ShouldBeFalse();

        (await CreateAsync(new NewUserRequest(username, Password))).IsSuccess.ShouldBeTrue();
        (await CreateAsync(new NewUserRequest(username, "another-password-that-is-fine-3", RoleCodes: ["no-such-role"]))).Error.Code.ShouldBe("role.not_found");
        (await SignedInAsync(username, Password)).AccessToken.ShouldNotBeNull();
    }

    [Fact]
    public async Task The_system_identity_cannot_be_made_into_a_person_who_signs_in()
    {
        var result = await CreateAsync(new NewUserRequest("system", Password));

        result.Error.Code.ShouldBe("user.system_immutable");
        (await LoginAsync("system", Password)).Response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_email_address_that_another_person_has_is_refused_and_the_persons_own_is_not()
    {
        var email = $"{NewName()}@example.test";
        var first = NewName();
        (await CreateAsync(new NewUserRequest(first, Password, Email: email))).IsSuccess.ShouldBeTrue();

        var second = await CreateAsync(new NewUserRequest(NewName(), Password, Email: email.ToUpperInvariant()));
        second.Error.Code.ShouldBe("user.email_in_use");

        (await CreateAsync(new NewUserRequest(first, Password, Email: email))).Value.ShouldBe(NewUserOutcome.Updated);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two\nlines")]
    public async Task A_name_with_nothing_in_it_or_with_control_characters_is_refused(string username)
    {
        var result = await CreateAsync(new NewUserRequest(username, Password));

        result.IsFailure.ShouldBeTrue();
        result.Error.FieldErrors!.Keys.ShouldBe(["username"]);
    }

    [Fact]
    public void The_request_never_writes_the_password_when_it_is_turned_into_text()
    {
        var text = new NewUserRequest("ada", "hunter2-hunter2", DisplayName: "Ada", RoleCodes: ["system-administrator"]).ToString();

        text.ShouldContain("ada");
        text.ShouldNotContain("hunter2");
    }

    // --- the command line --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_command_line_is_read_into_what_it_asks_for()
    {
        var (arguments, problem) = CreateUserCommand.Parse(
            ["--username", "ada", "--display-name", "Ada Lovelace", "--email", "ada@example.test", "--role", "system-administrator", "--role", "auditor", "--must-change-password", "--test"]);

        problem.ShouldBeNull();
        arguments.ShouldNotBeNull();
        arguments.Username.ShouldBe("ada");
        arguments.DisplayName.ShouldBe("Ada Lovelace");
        arguments.Email.ShouldBe("ada@example.test");
        arguments.Roles.ShouldBe(["system-administrator", "auditor"]);
        arguments.MustChangePassword.ShouldBeTrue();
        arguments.UseTestDatabases.ShouldBeTrue();
    }

    [Fact]
    public void Only_the_username_is_needed_and_nothing_else_is_assumed()
    {
        var (arguments, problem) = CreateUserCommand.Parse(["--username", "ada"]);

        problem.ShouldBeNull();
        arguments!.DisplayName.ShouldBeNull();
        arguments.Email.ShouldBeNull();
        arguments.Roles.ShouldBeEmpty();
        arguments.MustChangePassword.ShouldBeFalse();
        arguments.UseTestDatabases.ShouldBeFalse();
    }

    [Theory]
    [InlineData(new string[0], "--username is required.")]
    [InlineData(new[] { "--test" }, "--username is required.")]
    [InlineData(new[] { "--username" }, "--username needs a value.")]
    [InlineData(new[] { "--username", "--test" }, "--username needs a value.")]
    [InlineData(new[] { "--username", "ada", "--role" }, "--role needs a value.")]
    [InlineData(new[] { "--username", "ada", "--email", "--test" }, "--email needs a value.")]
    [InlineData(new[] { "--username", "ada", "--password", "hunter2" }, "The password is never taken from the command line")]
    [InlineData(new[] { "--username", "ada", "--shout" }, "Unknown argument '--shout'.")]
    [InlineData(new[] { "ada" }, "Unknown argument 'ada'.")]
    public void A_command_line_that_cannot_be_understood_says_what_is_wrong(string[] args, string expected)
    {
        var (arguments, problem) = CreateUserCommand.Parse(args);

        arguments.ShouldBeNull();
        problem.ShouldNotBeNull().ShouldStartWith(expected);
    }

    [Fact]
    public void The_password_given_on_the_command_line_is_not_echoed_in_the_refusal()
    {
        var (_, problem) = CreateUserCommand.Parse(["--username", "ada", "--password", "hunter2-secret"]);

        problem.ShouldNotBeNull().ShouldNotContain("hunter2-secret");
    }

    [Theory]
    [InlineData(null, null, false, true)]
    [InlineData("Development", null, false, true)]
    [InlineData(null, "Development", false, true)]
    [InlineData("development", "DEVELOPMENT", false, true)]
    [InlineData("", "", false, true)]
    [InlineData("  ", null, false, true)]
    [InlineData("Production", null, false, false)]
    [InlineData(null, "Production", false, false)]
    [InlineData("Staging", null, false, false)]
    [InlineData("Testing", null, false, false)]
    [InlineData("Development", "Production", false, false)]
    [InlineData("Production", "Development", false, false)]
    [InlineData("Production", null, true, true)]
    [InlineData("Staging", "Production", true, true)]
    public void It_runs_in_development_or_on_the_test_databases_and_nowhere_else(string? dotnet, string? aspnet, bool test, bool allowed)
    {
        string? Environment(string name) => name switch
        {
            "DOTNET_ENVIRONMENT" => dotnet,
            "ASPNETCORE_ENVIRONMENT" => aspnet,
            _ => null,
        };

        var refusal = CreateUserCommand.Refusal(Environment, test);

        (refusal is null).ShouldBe(allowed, refusal);
        if (!allowed)
        {
            refusal.ShouldNotBeNull().ShouldContain("development and tests only");
            refusal.ShouldContain("--test");
        }
    }

    // --- the command, run ---------------------------------------------------------------------------------------------------------------

    private static IConfiguration TestOwner() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MainOwner"] = TestDatabases.ConnectionString(DatabaseRoles.MainOwner, "mainDB") })
        .Build();

    private static Func<string, string?> Env(string? password, string? environment = null) => name => name switch
    {
        CreateUserCommand.PasswordVariable => password,
        "DOTNET_ENVIRONMENT" => environment,
        _ => null,
    };

    private static async Task<(int Exit, string Out, string Error)> RunAsync(string[] args, Func<string, string?> environment, IConfiguration? configuration = null)
    {
        await TestDatabases.EnsureMigratedAsync();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = await CreateUserCommand.RunAsync(args, environment, output, error, configuration ?? TestOwner(), Ct);
        return (exit, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task The_command_makes_a_person_in_the_test_database_prints_one_line_and_never_the_password()
    {
        var username = NewName();

        var (exit, output, error) = await RunAsync(["--username", username, "--role", "system-administrator", "--test"], Env(Password));

        exit.ShouldBe(0, error);
        output.ShouldBe($"created user '{username}'{Environment.NewLine}");
        error.ShouldBeEmpty();
        (output + error).ShouldNotContain(Password);

        var client = await SignedInAsync(username, Password);
        using var permissions = await client.GetAsync("/api/v1/me/permissions");
        (await permissions.ReadJsonAsync()).GetProperty("permissions").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Running_it_again_says_updated_and_the_new_password_is_the_one_that_works()
    {
        var username = NewName();
        (await RunAsync(["--username", username, "--test"], Env(Password))).Exit.ShouldBe(0);

        var (exit, output, error) = await RunAsync(["--username", username, "--must-change-password", "--test"], Env("the-password-of-the-second-run-2"));

        exit.ShouldBe(0, error);
        output.ShouldBe($"updated user '{username}'{Environment.NewLine}");
        (await LoginAsync(username, Password)).Response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var (_, response) = await LoginAsync(username, "the-password-of-the-second-run-2");
        using (response)
        {
            (await response.ReadJsonAsync()).GetProperty("user").GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Outside_development_it_refuses_before_looking_at_the_password_or_touching_any_database()
    {
        var username = NewName();
        var unreachable = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MainOwner"] = "Host=nowhere.invalid;Database=mainDB;Username=erp_main_owner;Timeout=1" })
            .Build();

        var (exit, output, error) = await RunAsync(["--username", username], Env(Password, environment: "Production"), unreachable);

        exit.ShouldBe(1);
        output.ShouldBeEmpty();
        error.ShouldContain("development and tests only");
        error.ShouldContain("'Production'");
        error.ShouldNotContain(Password);
        (await ReadAsync(db => db.Users.AnyAsync(user => user.Username == username, Ct))).ShouldBeFalse();
    }

    [Fact]
    public async Task Outside_development_the_test_databases_are_still_allowed()
    {
        var username = NewName();

        var (exit, output, _) = await RunAsync(["--username", username, "--test"], Env(Password, environment: "Production"));

        exit.ShouldBe(0);
        output.ShouldBe($"created user '{username}'{Environment.NewLine}");
    }

    [Fact]
    public async Task Without_the_password_variable_it_asks_for_it_and_does_nothing()
    {
        var username = NewName();

        var (exit, output, error) = await RunAsync(["--username", username, "--test"], Env(password: null));

        exit.ShouldBe(2);
        output.ShouldBeEmpty();
        error.ShouldContain(CreateUserCommand.PasswordVariable);
        (await ReadAsync(db => db.Users.AnyAsync(user => user.Username == username, Ct))).ShouldBeFalse();
    }

    [Fact]
    public async Task A_password_the_policy_refuses_is_reported_in_the_policys_words_and_without_being_printed()
    {
        var username = NewName();

        var (exit, output, error) = await RunAsync(["--username", username, "--test"], Env("tooshort"));

        exit.ShouldBe(1);
        output.ShouldBeEmpty();
        error.ShouldContain("Use at least 10 characters.");
        error.ShouldNotContain("tooshort");
        (await ReadAsync(db => db.Users.AnyAsync(user => user.Username == username, Ct))).ShouldBeFalse();
    }

    [Fact]
    public async Task A_role_that_does_not_exist_is_reported_and_nothing_is_made()
    {
        var username = NewName();

        var (exit, _, error) = await RunAsync(["--username", username, "--role", "ghost", "--test"], Env(Password));

        exit.ShouldBe(1);
        error.ShouldContain("ghost");
        (await ReadAsync(db => db.Users.AnyAsync(user => user.Username == username, Ct))).ShouldBeFalse();
    }

    [Fact]
    public async Task A_command_line_that_is_wrong_exits_with_two_and_the_usage()
    {
        var (exit, output, error) = await RunAsync(["--test"], Env(Password));

        exit.ShouldBe(2);
        output.ShouldBeEmpty();
        error.ShouldContain("--username is required.");
        error.ShouldContain("Usage:");
    }

    [Fact]
    public async Task A_database_that_cannot_be_reached_is_reported_without_a_stack_trace_and_without_the_password()
    {
        var unreachable = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MainOwner"] = "Host=nowhere.invalid;Database=mainDB;Username=erp_main_owner;Timeout=1" })
            .Build();

        var (exit, output, error) = await RunAsync(["--username", NewName(), "--test"], Env(Password), unreachable);

        exit.ShouldBe(1);
        output.ShouldBeEmpty();
        error.ShouldStartWith("create-user failed:");
        error.ShouldNotContain(Password);
        error.ShouldNotContain(" at ", Case.Sensitive);
    }
}
