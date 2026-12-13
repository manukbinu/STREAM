using CompanyERP.Identity.Application.Authentication;
using System.Globalization;
using System.Text.Json;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;
using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// No secret that exists in a run of the platform appears anywhere in the activity log: not a password anybody typed (right or wrong, first or new), not the hash of one, not an
/// access token or a refresh token or the hash of one, not an API key and not the key tokens are signed with. The test makes every kind of change the platform has, for real,
/// remembers every secret it meets along the way, and then looks for each of them in every column of every row of the log.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ActivitySecretsTests(PlatformFixture platform)
{
    private static string NewSecret(string prefix) => $"{prefix}-{Guid.NewGuid():N}A1!";

    private readonly List<(string Label, string Value)> _secrets = [];

    private void Remember(string label, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            _secrets.Add((label, value));
        }
    }

    private async Task RememberHashesAsync(string label, params long[] userIds)
    {
        foreach (var row in await AdminDb.RowsAsync("SELECT password_hash FROM identity.users WHERE id = ANY(@ids) AND password_hash IS NOT NULL", ("ids", userIds)))
        {
            Remember($"{label}: a password hash", row[0]);
        }

        foreach (var row in await AdminDb.RowsAsync(
            "SELECT t.token_hash FROM identity.refresh_tokens t JOIN identity.user_sessions s ON s.id = t.session_id WHERE s.user_id = ANY(@ids)", ("ids", userIds)))
        {
            Remember($"{label}: a refresh token hash", row[0]);
        }
    }

    private void RememberTokens(string label, AuthClient client)
    {
        Remember($"{label}: an access token", client.AccessToken);
        Remember($"{label}: a refresh token", client.RefreshCookie);
    }

    /// <summary>The newest entry there is now: what a test is about to make comes after it.</summary>
    private static async Task<long> LastEntryAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT coalesce(max(id), 0) FROM activity.activity_logs", connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(Ct), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Every secret that was met, looked for in the whole of every entry the run made (every column, as JSON): the ones that are found, with the entries that
    /// hold them. The secrets are new for each run, so only entries after <paramref name="after"/> can hold them; the shared test database keeps the
    /// entries of every earlier run, which grow without end, and reading all of them for every secret takes longer than any test should.
    /// </summary>
    private static async Task<Dictionary<string, long[]>> FoundInTheLogAsync(IReadOnlyList<(string Label, string Value)> secrets, long after)
    {
        await using var connection = new NpgsqlConnection(TestDatabases.ActivityOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT s.label, array_agg(t.id ORDER BY t.id)
            FROM activity.activity_logs t
            CROSS JOIN LATERAL (SELECT to_jsonb(t)::text AS whole) r
            JOIN unnest(@labels, @values) AS s(label, value) ON strpos(r.whole, s.value) > 0
            WHERE t.id > @after
            GROUP BY s.label
            """, connection) { CommandTimeout = 120 };
        command.Parameters.AddWithValue("labels", secrets.Select(secret => secret.Label).ToArray());
        command.Parameters.AddWithValue("values", secrets.Select(secret => secret.Value).ToArray());
        command.Parameters.AddWithValue("after", after);

        var found = new Dictionary<string, long[]>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            found[reader.GetString(0)] = reader.GetFieldValue<long[]>(1);
        }

        return found;
    }

    [Fact]
    public async Task The_scan_finds_a_secret_in_any_column_so_that_finding_none_means_something()
    {
        var after = await LastEntryAsync();
        var canary = NewSecret("canary");
        var inDescription = NewSecret("in-description");
        var inValues = NewSecret("in-values");
        var inMetadata = NewSecret("in-metadata");
        var inUserAgent = NewSecret("in-browser");

        await AuditProbe.IngestAsync(platform,
            new ProbeEntry { EntityName = AuditProbe.NewEntity(), ActionDescription = $"Text with {inDescription} inside", NewValues = new { note = inValues }, AdditionalMetadata = new { detail = inMetadata }, BrowserInformation = inUserAgent },
            new ProbeEntry { EntityName = AuditProbe.NewEntity(), ActionDescription = "Another, with nothing", NewValues = new { fine = true } });

        var found = await FoundInTheLogAsync(
        [
            ("description", inDescription), ("new values", inValues), ("metadata", inMetadata), ("browser", inUserAgent), ("not there", canary),
        ], after);

        found.Keys.Order().ShouldBe(["browser", "description", "metadata", "new values"]);
    }

    [Fact]
    public async Task Nothing_the_platform_does_writes_a_password_a_hash_a_token_or_a_key_to_the_activity_log()
    {
        var after = await LastEntryAsync();

        // Secrets of the run before anybody has done anything: what the services are configured with, and what the tests sign in with.
        Remember("the internal API key", ServiceFactory<AuditApi>.InternalKey);
        foreach (var line in TestSigningKey.Pem.Split('\n').Where(line => line.Length >= 40 && !line.StartsWith("-----", StringComparison.Ordinal)))
        {
            Remember("the key access tokens are signed with", line.Trim());
        }

        var admin = await UsersTestKit.AdministratorAsync(platform);
        Remember("the administrator's password", TestAccounts.DefaultPassword);
        RememberTokens("the administrator", admin.Identity);
        await RememberHashesAsync("administrator", admin.User.Id);

        // ---- A person is made, and signs in: with a password they will have to replace ----------------------------------------------------------------------------------
        var first = NewSecret("First-Password");
        var person = await UsersTestKit.CreateUserAsync(admin, password: first);
        var personId = UsersTestKit.IdOf(person);
        var username = person.StringProperty("username")!;
        Remember("a first password (given to a new person)", first);
        await RememberHashesAsync("after creating the person", personId);

        var visitor = await UsersTestKit.SignInAsync(platform, person, first);
        RememberTokens("signed in", visitor.Identity);
        var firstCookie = visitor.Identity.RefreshCookie;

        // ---- Failures: wrong passwords, an unknown account, a stolen refresh token ----------------------------------------------------------------------------------------
        var wrongForKnown = NewSecret("Wrong-For-A-Known-Account");
        var wrongForUnknown = NewSecret("Wrong-For-An-Unknown-Account");
        Remember("a wrong password for a known account", wrongForKnown);
        Remember("a wrong password for an unknown account", wrongForUnknown);
        (await visitor.Identity.LoginAsync(username, wrongForKnown)).Dispose();
        (await visitor.Identity.LoginAsync($"nobody-{Guid.NewGuid():N}", wrongForUnknown)).Dispose();
        await visitor.Identity.SignInAsync(new TestUser(personId, username, string.Empty, first));
        RememberTokens("signed in again", visitor.Identity);

        (await visitor.Identity.RefreshAsync()).Dispose();
        RememberTokens("after a refresh", visitor.Identity);
        var spent = visitor.Identity.RefreshCookie;
        (await visitor.Identity.RefreshAsync()).Dispose();
        RememberTokens("after a second refresh", visitor.Identity);
        visitor.Identity.RefreshCookie = spent;
        (await visitor.Identity.RefreshAsync()).Dispose(); // a spent token presented again: the session is ended and a security alert is written
        Remember("a spent refresh token", spent);
        Remember("the first refresh token", firstCookie);

        // ---- The person changes their password, wrongly and then rightly ------------------------------------------------------------------------------------------------
        await visitor.Identity.SignInAsync(new TestUser(personId, username, string.Empty, first));
        var second = NewSecret("Second-Password");
        var wrongCurrent = NewSecret("Wrong-Current-Password");
        Remember("a password chosen by the person", second);
        Remember("a wrong current password", wrongCurrent);
        (await visitor.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = wrongCurrent, newPassword = NewSecret("Never-Used") })).Dispose();
        (await visitor.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = first, newPassword = second })).Dispose();
        await RememberHashesAsync("after the person changed their password", personId);

        // ---- The administrator resets it, edits the person, gives and takes roles, access and permissions ---------------------------------------------------------------------
        var reset = NewSecret("Reset-Password");
        Remember("a password set by an administrator", reset);
        (await admin.IdentityPostAsync(UsersTestKit.Url(personId, "reset-password"), new { newPassword = reset })).Dispose();
        await RememberHashesAsync("after the reset", personId);
        person = await (await admin.IdentityGetAsync(UsersTestKit.Url(personId))).ReadJsonAsync();
        (await admin.IdentityPutAsync(UsersTestKit.Url(personId), new { displayName = "Secret Tester", email = $"{username}@changed.test", version = UsersTestKit.VersionOf(person) })).Dispose();
        (await admin.IdentityPostAsync(UsersTestKit.Url(personId, "deactivate"))).Dispose();
        (await admin.IdentityPostAsync(UsersTestKit.Url(personId, "activate"))).Dispose();

        var role = await (await admin.IdentityPostAsync("/api/v1/administration/roles", new { code = $"sec-{Guid.NewGuid():N}"[..20], name = $"Secrets {Guid.NewGuid():N}"[..14], description = "d" })).ReadJsonAsync();
        var roleId = role.GetProperty("id").GetInt64();
        var version = (await (await admin.IdentityGetAsync($"/api/v1/administration/roles/{roleId}/permissions")).ReadJsonAsync()).GetProperty("version").GetInt64();
        (await admin.IdentityPutAsync($"/api/v1/administration/roles/{roleId}/permissions", new { version, grants = new[] { new { node = "administration.basic.companies.company", action = "view" } } })).Dispose();
        (await admin.IdentityPostAsync($"/api/v1/administration/roles/{roleId}/users", new { userId = personId })).Dispose();
        (await admin.IdentityPostAsync(UsersTestKit.Url(personId, "permissions"), new { node = "administration.basic.users.user", action = "view", effect = "deny", reason = "secrets test" })).Dispose();
        (await admin.IdentityDeleteAsync($"/api/v1/administration/roles/{roleId}/users/{personId}")).Dispose();

        // ---- The person signs in with the password the administrator gave them, and chooses their own ----------------------------------------------------------------
        var fourth = NewSecret("Fourth-Password");
        Remember("the password chosen after a reset", fourth);
        var again = await UsersTestKit.SignInAsync(platform, person, reset);
        RememberTokens("signed in after a reset", again.Identity);
        (await again.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = reset, newPassword = fourth })).Dispose();
        await RememberHashesAsync("after the last change", personId);

        // ---- The person forgets it, and chooses another from the link that is emailed to them ------------------------------------------------------------------------
        var fromTheLink = NewSecret("Password-From-A-Link");
        Remember("a password chosen from a reset link", fromTheLink);
        (await visitor.Identity.PublicPostAsync("/api/v1/auth/forgot-password", new { usernameOrEmail = username })).Dispose();
        var resetToken = await platform.Email.TokenAsync($"{username}@changed.test");
        Remember("a password reset token", resetToken);
        Remember("a password reset token's hash", RefreshTokenSecret.Hash(resetToken));
        (await visitor.Identity.PublicPostAsync("/api/v1/auth/reset-password", new { token = resetToken, newPassword = fromTheLink })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await RememberHashesAsync("after the reset by link", personId);

        // ---- The administrator sets up email, with a mail password and a client secret ------------------------------------------------------------------------------
        var mailPassword = NewSecret("Mail-Password");
        var clientSecret = NewSecret("Client-Secret");
        Remember("the mail password", mailPassword);
        Remember("the Microsoft 365 client secret", clientSecret);
        const string mail = "/api/v1/administration/mail-configuration";
        var mailVersion = (await (await admin.IdentityGetAsync(mail)).ReadJsonAsync()).GetProperty("version");
        (await admin.IdentityPutAsync(mail, new
        {
            isEnabled = false, method = "smtp", host = "smtp.example.test", port = 587, useTls = true, username = "mailer", password = mailPassword,
            tenantId = "a-tenant", clientId = "a-client", clientSecret, resetSubject = "Reset your password", resetBody = "Open {link}", version = mailVersion,
        })).StatusCode.ShouldBe(HttpStatusCode.OK);

        // ---- A person sets up their own mail, with the password of their mailbox (docs/adr/0048) ------------------------------------------------------------------------
        var mailboxPassword = NewSecret("Mailbox-Password");
        Remember("the mailbox password of a person", mailboxPassword);
        var mailPerson = await Visitor.SignInAsync(platform);
        (await mailPerson.IdentityPutAsync("/api/v1/me/mail-account", new { address = $"{mailPerson.User.Username}@mailbox.test", senderName = "A Person", username = (string?)null, password = mailboxPassword, version = (long?)null }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await mailPerson.IdentityPostAsync("/api/v1/me/mail-account/test")).Dispose();
        (await again.Identity.LogoutAsync()).Dispose();
        (await visitor.Identity.LogoutAsync()).Dispose();

        // ---- Companies, branches, financial years, the working context and appearance -----------------------------------------------------------------------------------
        var (manager, company) = await FinancialKit.WorkingAsync(platform);
        var companyId = company.Id();
        var branch = await manager.MakeBranchAsync(companyId);
        var year = await manager.MakeYearAsync(companyId, 2038, "quarterly");
        await manager.OpenEverythingAsync(companyId, year);
        await manager.DoAsync(FinancialKit.PeriodUrl(year.PeriodIds()[0]), "close", companyId);
        await manager.DoAsync(FinancialKit.PeriodUrl(year.PeriodIds()[0]), "reopen", companyId, new { reason = "a reason with no secret in it" });
        (await manager.PostAsync($"/api/v1/administration/companies/{companyId}/deactivate")).Dispose();
        (await manager.SendAsync(HttpMethod.Put, "/api/v1/me/working-context", new { companyId, branchId = branch.Id(), financialPeriodId = year.PeriodIds()[0] })).Dispose();
        (await manager.SendAsync(HttpMethod.Put, "/api/v1/settings/preferences", new { settings = new Dictionary<string, string> { ["appearance.mode"] = "dark" } })).Dispose();
        (await manager.SendAsync(HttpMethod.Delete, "/api/v1/settings/preferences")).Dispose();

        await RememberHashesAsync("at the end", personId, admin.User.Id);
        await ActivityWatch.DuringAsync(platform, () => Task.CompletedTask); // everything that is waiting is delivered

        // ---- Nothing of it is in the log -------------------------------------------------------------------------------------------------------------------------------------
        var found = await FoundInTheLogAsync(_secrets, after);

        found.ShouldBeEmpty($"these secrets are in the activity log (label: ids of entries): {string.Join("; ", found.Select(pair => $"{pair.Key}: {string.Join(",", pair.Value.Take(5))}"))}");
        _secrets.Count.ShouldBeGreaterThan(25, "a scan that looked for few secrets proves little");
        _secrets.ShouldAllBe(secret => secret.Value.Length >= 12, "a secret too short to be told from other text would be found by chance");

        // And what was done is there: the log is not empty because nothing was logged.
        var entries = await AuditProbe.ReadAsync(
            platform,
            $"{AuditProbe.BasePath}/users/{personId.ToString(CultureInfo.InvariantCulture)}?limit=200",
            (await AdminPerson.CreateAsync(platform, PermissionCodes.Administration.Activity.ActivityLogs.ActivityLog.View)).UseEveryCompany().Token);
        entries.GetProperty("items").EnumerateArray().Select(item => item.StringProperty("activityType")).ShouldContain("Login");
        entries.GetProperty("items").EnumerateArray().Select(item => item.StringProperty("activityType")).ShouldContain("ChangePassword");
    }
}
