using System.Collections.Concurrent;
using System.Text.Json;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>The mail configuration: who may touch it, what is kept secret, and that the reset message is the one written there.</summary>
[Collection(SharedPlatform.Name)]
public sealed class MailConfigurationTests(PlatformFixture platform) : IAsyncLifetime
{
    private const string Url = "/api/v1/administration/mail-configuration";

    public async ValueTask InitializeAsync() => await ClearAsync();

    /// <summary>There is one configuration for the whole database, and other tests expect none.</summary>
    public async ValueTask DisposeAsync() => await ClearAsync();

    private static async Task ClearAsync()
    {
        await using var connection = new Npgsql.NpgsqlConnection(CompanyERP.TestSupport.TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new Npgsql.NpgsqlCommand("DELETE FROM identity.mail_configurations", connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private static object Settings(string? password = "the-mail-password-1", string host = "smtp.example.test", string body = "Dear {name}, open {link} within {minutes} minutes.", long? version = null) => new
    {
        isEnabled = true,
        method = "smtp",
        senderAddress = "no-reply@example.test",
        senderName = "Example",
        host,
        port = 587,
        useTls = true,
        username = "no-reply@example.test",
        password,
        tenantId = (string?)null,
        clientId = (string?)null,
        clientSecret = (string?)null,
        resetSubject = "A new password for {username}",
        resetBody = body,
        version,
    };

    [Fact]
    public async Task The_password_is_stored_encrypted_and_never_sent_back_and_an_empty_one_keeps_it()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);

        using var saved = await admin.IdentityPutAsync(Url, Settings());
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var text = await saved.Content.ReadAsStringAsync(Ct);
        text.ShouldNotContain("the-mail-password-1");
        var body = await saved.ReadJsonAsync();
        body.GetProperty("hasPassword").GetBoolean().ShouldBeTrue();

        using var again = await admin.IdentityPutAsync(Url, Settings(password: null, version: body.GetProperty("version").GetInt64()));
        again.StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = platform.Identity.Services.CreateAsyncScope();
        var row = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().MailConfigurations.AsNoTracking().SingleAsync(Ct);
        row.ProtectedPassword.ShouldNotBeNull().ShouldNotContain("the-mail-password-1");
        scope.ServiceProvider.GetRequiredService<IMailSecretProtector>().Unprotect(row.ProtectedPassword).ShouldBe("the-mail-password-1");
    }

    [Fact]
    public async Task A_saved_password_is_not_carried_to_another_server()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        using var saved = await admin.IdentityPutAsync(Url, Settings());
        var version = (await saved.ReadJsonAsync()).GetProperty("version").GetInt64();

        using var moved = await admin.IdentityPutAsync(Url, Settings(password: null, host: "smtp.elsewhere.test", version: version));

        moved.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await moved.ReadJsonAsync()).GetProperty("errors").TryGetProperty("password", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task A_message_without_the_link_is_refused()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);

        using var response = await admin.IdentityPutAsync(Url, Settings(body: "Nothing to click"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Somebody_without_the_permission_can_neither_read_nor_change_it()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        var person = await UsersTestKit.CreateUserAsync(admin, password: "a-password-for-nobody-1");
        var visitor = await UsersTestKit.SignInAsync(platform, person, "a-password-for-nobody-1");
        (await visitor.IdentityPostAsync("/api/v1/auth/change-password", new { currentPassword = "a-password-for-nobody-1", newPassword = "a-password-for-nobody-2" })).Dispose();

        (await visitor.IdentityGetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await visitor.IdentityPutAsync(Url, Settings())).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await visitor.IdentityPostAsync($"{Url}/test", new { to = "a@example.test" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_reset_email_says_what_was_written_here()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        (await admin.IdentityPutAsync(Url, Settings())).Dispose();
        var user = await TestAccounts.CreateUserAsync(platform.Identity.Services);

        (await admin.Identity.PublicPostAsync("/api/v1/auth/forgot-password", new { usernameOrEmail = user.Email })).Dispose();

        await platform.Email.TokenAsync(user.Email);
        var message = platform.Email.To(user.Email).Single();
        message.Subject.ShouldBe($"A new password for {user.Username}");
        message.Body.ShouldStartWith($"Dear Test {user.Username}, open ");
        message.Body.ShouldEndWith("within 30 minutes.");
    }

    [Fact]
    public async Task A_test_email_before_anything_is_configured_says_so()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);

        using var response = await admin.IdentityPostAsync($"{Url}/test", new { to = "a@example.test" });

        (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.not_configured");
    }
}
