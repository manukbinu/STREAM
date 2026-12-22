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

    /// <summary>The organization's own mailbox in the tests: what enquiries leave from and suppliers answer to.</summary>
    public const string OrganizationAddress = "system@example.test";

    public const string OrganizationName = "The system";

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
            senderAddress = OrganizationAddress,
            senderName = OrganizationName,
            host = "smtp.example.test",
            port = 2525,
            useTls = true,
            username = OrganizationAddress,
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

    /// <summary>The organization's mail is a Microsoft 365 mailbox, which can be read as well: what is in it is what a test puts into <see cref="PlatformFixture.Mailbox"/>.</summary>
    public static async Task SendThroughMicrosoft365Async(PlatformFixture platform)
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        using var saved = await admin.IdentityPutAsync(OrganizationUrl, new
        {
            isEnabled = true,
            method = "microsoft365",
            senderAddress = OrganizationAddress,
            senderName = OrganizationName,
            host = (string?)null,
            port = 587,
            useTls = true,
            username = (string?)null,
            password = (string?)null,
            tenantId = "11111111-2222-3333-4444-555555555555",
            clientId = "66666666-7777-8888-9999-000000000000",
            clientSecret = "the-client-secret-for-the-tests-1",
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
