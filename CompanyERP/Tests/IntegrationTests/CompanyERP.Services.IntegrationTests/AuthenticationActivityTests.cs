using System.Globalization;
using CompanyERP.Common.Infrastructure.Outbox;
using CompanyERP.Contracts.Activity;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// Signing in, signing out, failing to, changing a password and a stolen token all leave a record in the activity log, in the separate
/// database, written by the real pipeline: and no password, token or hash is anywhere in it.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class AuthenticationActivityTests(PlatformFixture platform)
{
    private sealed record Entry(string ActivityType, string EntityName, string RecordId, long? UserId, string? Username, string Description, string? Metadata);

    private static string Id(long value) => value.ToString(CultureInfo.InvariantCulture);

    private AuthClient NewClient() => new(platform.Identity.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false }));

    /// <summary>Delivers everything waiting in Identity's outbox to the Audit service, as the background dispatcher does.</summary>
    private async Task DrainAsync()
    {
        var dispatcher = ActivatorUtilities.CreateInstance<OutboxDispatcher<IdentityDbContext>>(platform.Identity.Services);

        for (var round = 0; round < 30; round++)
        {
            if ((await dispatcher.DispatchOnceAsync(Ct)).Delivered == 0)
            {
                return;
            }
        }
    }

    private static async Task<DateTimeOffset> DatabaseNowAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT now()", connection);
        return (DateTime)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<List<Entry>> SecurityEventsAsync(long userId)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT activity_type, entity_name, record_id, user_id, username, action_description, additional_metadata::text
            FROM activity.activity_logs
            WHERE user_id = @user AND activity_type = ANY(@types)
            ORDER BY id
            """, connection);
        command.Parameters.AddWithValue("user", userId);
        command.Parameters.AddWithValue("types", new[]
        {
            ActivityTypes.Login, ActivityTypes.FailedLogin, ActivityTypes.Logout, ActivityTypes.SecurityAlert, ActivityTypes.ChangePassword,
        });

        var entries = new List<Entry>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            entries.Add(new Entry(
                reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetInt64(3),
                reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return entries;
    }

    /// <summary>How many rows written since <paramref name="since"/> contain the text anywhere, in any column.</summary>
    private static async Task<long> RowsContainingAsync(DateTimeOffset since, string text)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM activity.activity_logs l WHERE l.created_at >= @since AND strpos(row_to_json(l)::text, @text) > 0", connection);
        command.Parameters.AddWithValue("since", since);
        command.Parameters.AddWithValue("text", text);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task Sign_ins_failures_password_changes_sign_outs_and_theft_are_all_in_the_log_and_no_secret_is()
    {
        var since = await DatabaseNowAsync();
        var user = await TestAccounts.CreateUserAsync(platform.Identity.Services);
        var passwordHash = await TestAccounts.ReadAsync(platform.Identity.Services, db => db.Users.Where(candidate => candidate.Id == user.Id).Select(candidate => candidate.PasswordHash!).SingleAsync(Ct));

        const string wrongPassword = "Marker-Of-A-Wrong-Password-4417";
        const string newPassword = "Marker-Of-A-New-Password-9902";

        var secrets = new List<string> { wrongPassword, newPassword, user.Password, passwordHash };

        // A wrong password.
        using (var failed = await NewClient().LoginAsync(user.Username, wrongPassword))
        {
            failed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        // A sign-in, a refresh, and then the first refresh token shown again: someone has a copy.
        var thief = NewClient();
        await thief.SignInAsync(user);
        var firstSession = TokenForge.SessionIdOf(thief.AccessToken!);
        var firstRefresh = thief.RefreshCookie!;
        secrets.Add(thief.AccessToken!);
        secrets.Add(firstRefresh);

        (await thief.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.OK);
        secrets.Add(thief.RefreshCookie!);
        secrets.Add(thief.AccessToken!);

        thief.RefreshCookie = firstRefresh;
        (await thief.RefreshAsync()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // A second sign-in that changes its password and then signs out.
        var owner = NewClient();
        await owner.SignInAsync(user);
        var secondSession = TokenForge.SessionIdOf(owner.AccessToken!);
        secrets.Add(owner.AccessToken!);
        secrets.Add(owner.RefreshCookie!);

        using (var change = await owner.PostAsync("/api/v1/auth/change-password", new { currentPassword = user.Password, newPassword }))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await owner.LogoutAsync()).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await DrainAsync();

        var events = await SecurityEventsAsync(user.Id);

        events.Count(e => e.ActivityType == ActivityTypes.FailedLogin).ShouldBe(1);
        events.Single(e => e.ActivityType == ActivityTypes.FailedLogin).Description.ShouldBe($"Failed sign-in for '{user.Username}'");
        events.Single(e => e.ActivityType == ActivityTypes.FailedLogin).Metadata.ShouldNotBeNull().ShouldContain("wrong_password");

        var logins = events.Where(e => e.ActivityType == ActivityTypes.Login).ToList();
        logins.Count.ShouldBe(2);
        logins.Select(login => login.RecordId).ShouldBe([Id(firstSession), Id(secondSession)], ignoreOrder: true);
        logins.ShouldAllBe(login => login.EntityName == "UserSession" && login.Username == user.Username);

        var theft = events.Single(e => e.ActivityType == ActivityTypes.SecurityAlert);
        theft.EntityName.ShouldBe("UserSession");
        theft.RecordId.ShouldBe(Id(firstSession));
        theft.Description.ShouldContain("used refresh token");

        var changed = events.Single(e => e.ActivityType == ActivityTypes.ChangePassword);
        changed.EntityName.ShouldBe("User");
        changed.RecordId.ShouldBe(Id(user.Id));

        var signedOut = events.Single(e => e.ActivityType == ActivityTypes.Logout);
        signedOut.RecordId.ShouldBe(Id(secondSession));

        foreach (var secret in secrets)
        {
            (await RowsContainingAsync(since, secret)).ShouldBe(0, "no password, token or hash may ever be written to the activity log");
        }
    }

    [Fact]
    public async Task A_failed_sign_in_for_a_name_that_does_not_exist_is_logged_with_a_fingerprint_and_never_what_was_typed()
    {
        var since = await DatabaseNowAsync();
        var plausibleName = $"nobody-{Guid.NewGuid():N}";
        const string passwordThatLooksLikeAName = "Hunter2Passphrase5528";
        const string passwordWithSpaces = "my secret passphrase with spaces 5528";

        (await NewClient().LoginAsync(plausibleName, "whatever")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await NewClient().LoginAsync(passwordThatLooksLikeAName, "whatever")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await NewClient().LoginAsync(passwordWithSpaces, "whatever")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        await DrainAsync();

        (await RowsContainingAsync(since, "Failed sign-in for an unknown account (name fingerprint ")).ShouldBeGreaterThanOrEqualTo(3, "each attempt is logged, so a guessing attack can be seen");
        (await RowsContainingAsync(since, plausibleName)).ShouldBe(0, "what was typed is never kept, even when it looks like a username: it may be a password");
        (await RowsContainingAsync(since, passwordThatLooksLikeAName)).ShouldBe(0);
        (await RowsContainingAsync(since, "my secret passphrase")).ShouldBe(0);
    }
}
