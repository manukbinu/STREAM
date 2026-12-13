using System.Net;
using CompanyERP.TestSupport;
using Npgsql;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>What the tests that send mail as a person share: the organization's way of sending, and a real person in Identity who has set up their own mail.</summary>
internal static class MailTestKit
{
    private const string OrganizationUrl = "/api/v1/administration/mail-configuration";
    private const string AccountUrl = "/api/v1/me/mail-account";
    public const string MailboxPassword = "the-mailbox-password-for-the-tests-1";

    /// <summary>There is one organization configuration for the whole database, and other tests expect none.</summary>
    public static async Task ClearOrganizationAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("DELETE FROM identity.mail_configurations", connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>The organization sends through a mail server (what is handed to it is captured, nothing leaves the machine).</summary>
    public static async Task SendThroughAMailServerAsync(PlatformFixture platform)
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        using var saved = await admin.IdentityPutAsync(OrganizationUrl, new
        {
            isEnabled = true,
            method = "smtp",
            senderAddress = "system@example.test",
            senderName = "The system",
            host = "smtp.example.test",
            port = 2525,
            useTls = true,
            username = "system@example.test",
            password = "the-system-password-1",
            tenantId = (string?)null,
            clientId = (string?)null,
            clientSecret = (string?)null,
            resetSubject = "A new password for {username}",
            resetBody = "Dear {name}, open {link} within {minutes} minutes.",
            version = (long?)null,
        });
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>A real person in Identity who has set up their own mail (address and mailbox password).</summary>
    public static async Task<(TestUser User, string Address, string Name)> PersonWithMailAsync(PlatformFixture platform)
    {
        var user = await TestAccounts.CreateUserAsync(platform.Identity.Services);
        var visitor = await Visitor.SignInAsync(platform, user);
        var address = $"{user.Username}@stream-energy.example.test";
        const string Name = "Sales Desk";
        using var saved = await visitor.IdentityPutAsync(AccountUrl, new { address, senderName = Name, username = (string?)null, password = MailboxPassword, version = (long?)null });
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        return (user, address, Name);
    }
}
