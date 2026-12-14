using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Infrastructure.Persistence;
using CompanyERP.Services.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// A person's own mail (docs/adr/0048): the address mail goes out from when they send something themselves. What each way of sending asks of them, that the password is never given back and
/// the address is proved before the system sends as it, and that sending for them, from another service, is exactly once.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed partial class MyMailAccountTests(PlatformFixture platform) : IAsyncLifetime
{
    private const string Account = "/api/v1/me/mail-account";
    private const string OrganizationUrl = "/api/v1/administration/mail-configuration";
    private const string Password = "the-mailbox-password-1";

    public async ValueTask InitializeAsync()
    {
        await ClearOrganizationAsync();
        platform.Delivery.Reset();
    }

    /// <summary>There is one organization configuration for the whole database, and other tests expect none.</summary>
    public async ValueTask DisposeAsync()
    {
        await ClearOrganizationAsync();
        platform.Delivery.Reset();
    }

    private static async Task ClearOrganizationAsync()
    {
        await using var connection = new Npgsql.NpgsqlConnection(CompanyERP.TestSupport.TestDatabases.MainOwner);
        await connection.OpenAsync(Ct);
        await using var command = new Npgsql.NpgsqlCommand("DELETE FROM identity.mail_configurations", connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task SendThroughAMailServerAsync()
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

    private async Task SendThroughMicrosoft365Async()
    {
        var admin = await UsersTestKit.AdministratorAsync(platform);
        using var saved = await admin.IdentityPutAsync(OrganizationUrl, new
        {
            isEnabled = true,
            method = "microsoft365",
            senderAddress = "system@example.test",
            senderName = "The system",
            host = (string?)null,
            port = 587,
            useTls = true,
            username = (string?)null,
            password = (string?)null,
            tenantId = "tenant-of-the-tests",
            clientId = "client-of-the-tests",
            clientSecret = "the-client-secret-1",
            resetSubject = "A new password for {username}",
            resetBody = "Dear {name}, open {link} within {minutes} minutes.",
            version = (long?)null,
        });
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
    }

    private async Task<(Visitor Person, string Address)> PersonAsync()
    {
        var person = await Visitor.SignInAsync(platform);
        return (person, $"{person.User.Username}@suppliers-office.example.test");
    }

    private static object Settings(string address, string? password = null, string? name = null, string? username = null, long? version = null) =>
        new { address, senderName = name, username, password, version };

    private static async Task<JsonElement> SaveAsync(Visitor person, string address, string? password = null, long? version = null, string? name = null)
    {
        using var response = await person.IdentityPutAsync(Account, Settings(address, password, name, version: version));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private async Task<string> CodeSentToAsync(string address, int count = 1)
    {
        for (var attempt = 0; platform.Email.To(address).Count < count && attempt < 200; attempt++)
        {
            await Task.Delay(25, Ct);
        }

        platform.Email.To(address).Count.ShouldBe(count);
        var match = CodePattern().Match(platform.Email.To(address)[^1].Body);
        match.Success.ShouldBeTrue("the email holds the code");
        return match.Groups[1].Value;
    }

    [GeneratedRegex(@"code is (\d{6})")]
    private static partial Regex CodePattern();

    private async Task<HttpResponseMessage> InternalSendAsync(object body, string? key = ServiceFactory<IdentityApi>.InternalKey, string port = "7201")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, InternalRoutes()) { Content = JsonContent.Create(body) };
        request.Headers.Add(LocalPortStartupFilter.HeaderName, port);
        if (key is not null)
        {
            request.Headers.Add("X-Internal-Api-Key", key);
        }

        using var client = platform.Identity.CreateClient();
        return await client.SendAsync(request, Ct);
    }

    private static string InternalRoutes() => CompanyERP.Contracts.Activity.InternalRoutes.MailSend;

    private static object Mail(long sender, string requestId, string to = "buyer@supplier-office.example.test", string subject = "Request for quotation RFQ-26-00001", string[]? cc = null, object[]? attachments = null) => new
    {
        senderUserId = sender,
        requestId,
        to,
        cc,
        subject,
        body = "Please quote the items in the attached sheets.",
        attachments,
    };

    [Fact]
    public async Task Where_nothing_sends_mail_the_screen_says_to_ask_an_administrator()
    {
        var (person, _) = await PersonAsync();

        using var response = await person.IdentityGetAsync(Account);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var view = await response.ReadJsonAsync();
        view.StringProperty("mode").ShouldBe("none");
        view.GetProperty("canSend").GetBoolean().ShouldBeFalse();
        view.StringProperty("problem").ShouldNotBeNull().ShouldContain("administrator");
    }

    [Fact]
    public async Task A_person_starts_from_their_own_address_and_name_and_reads_nobody_elses()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();
        var other = await Visitor.SignInAsync(platform);

        var start = await (await person.IdentityGetAsync(Account)).ReadJsonAsync();
        start.StringProperty("suggestedAddress").ShouldBe(person.User.Email);
        start.StringProperty("suggestedName").ShouldBe($"Test {person.User.Username}");
        start.TryGetProperty("version", out var version).ShouldBeTrue();
        version.ValueKind.ShouldBe(JsonValueKind.Null);
        start.GetProperty("needsPassword").GetBoolean().ShouldBeTrue();
        start.StringProperty("problem").ShouldNotBeNull().ShouldContain("Settings, Mail");

        var saved = await SaveAsync(person, address, Password);
        saved.StringProperty("address").ShouldBe(address);
        saved.StringProperty("senderName").ShouldBe($"Test {person.User.Username}", "left empty, it is the person's name");

        var theirs = await (await other.IdentityGetAsync(Account)).ReadJsonAsync();
        theirs.TryGetProperty("address", out var theirAddress).ShouldBeTrue();
        theirAddress.ValueKind.ShouldBe(JsonValueKind.Null, "what one person saved is not another's");
    }

    [Fact]
    public async Task Through_a_mail_server_the_mailbox_password_is_stored_encrypted_and_mail_is_sent_signed_in_as_the_person()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();

        // Without the password the person cannot send, and is told what is missing.
        var withoutPassword = await SaveAsync(person, address);
        withoutPassword.GetProperty("canSend").GetBoolean().ShouldBeFalse();
        withoutPassword.StringProperty("problem").ShouldNotBeNull().ShouldContain("password");
        using (var refused = await person.IdentityPostAsync($"{Account}/test"))
        {
            (await refused.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.sender_not_configured");
        }

        using var saved = await person.IdentityPutAsync(Account, Settings(address, Password, "Sales desk", version: withoutPassword.GetProperty("version").GetInt64()));
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        (await saved.Content.ReadAsStringAsync(Ct)).ShouldNotContain(Password);
        var view = await saved.ReadJsonAsync();
        view.GetProperty("hasPassword").GetBoolean().ShouldBeTrue();
        view.GetProperty("canSend").GetBoolean().ShouldBeTrue();
        view.StringProperty("senderName").ShouldBe("Sales desk");

        await using (var scope = platform.Identity.Services.CreateAsyncScope())
        {
            var row = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().UserMailAccounts.AsNoTracking().SingleAsync(account => account.UserId == person.User.Id, Ct);
            row.ProtectedPassword.ShouldNotBeNull().ShouldNotContain(Password);
            scope.ServiceProvider.GetRequiredService<IMailSecretProtector>().Unprotect(row.ProtectedPassword).ShouldBe(Password);
        }

        // An empty password keeps the one saved.
        var kept = await SaveAsync(person, address, version: view.GetProperty("version").GetInt64(), name: "Sales desk");
        kept.GetProperty("hasPassword").GetBoolean().ShouldBeTrue();

        // A test email goes to the person's own address, through the organization's server, signed in as the person.
        using var tested = await person.IdentityPostAsync($"{Account}/test");
        tested.StatusCode.ShouldBe(HttpStatusCode.NoContent, await tested.Content.ReadAsStringAsync(Ct));
        var delivered = platform.Delivery.From(address).ShouldHaveSingleItem();
        delivered.Route.Method.ShouldBe("smtp");
        delivered.Route.Host.ShouldBe("smtp.example.test");
        delivered.Route.Port.ShouldBe(2525);
        delivered.Route.Username.ShouldBe(address, "the mailbox's own name, which is its address unless another is given");
        delivered.Route.Password.ShouldBe(Password);
        delivered.Route.SenderName.ShouldBe("Sales desk");
        delivered.Route.KeepCopy.ShouldBeTrue("SMTP files nothing, so the person is sent a copy");
        delivered.Message.To.ShouldBe(address);
    }

    [Fact]
    public async Task Somebody_who_saved_a_stale_form_is_told_to_reload_it()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();
        var first = await SaveAsync(person, address, Password);

        using var stale = await person.IdentityPutAsync(Account, Settings(address, version: first.GetProperty("version").GetInt64() + 1));
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var withoutAVersion = await person.IdentityPutAsync(Account, Settings(address));
        withoutAVersion.StatusCode.ShouldBe(HttpStatusCode.Conflict, "an account that exists is changed only from the version that was read");
    }

    [Fact]
    public async Task An_address_that_is_not_an_address_or_runs_onto_a_second_line_is_refused()
    {
        await SendThroughAMailServerAsync();
        var (person, _) = await PersonAsync();

        foreach (var bad in new[] { "not-an-address", string.Empty, "a@example.test\nBcc: x@example.test" })
        {
            using var response = await person.IdentityPutAsync(Account, Settings(bad));
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"'{bad}'");
        }
    }

    [Fact]
    public async Task Through_Microsoft_365_the_address_has_to_be_proved_with_a_code_before_the_system_sends_as_it()
    {
        await SendThroughMicrosoft365Async();
        var (person, address) = await PersonAsync();

        var saved = await SaveAsync(person, address);
        saved.StringProperty("mode").ShouldBe("microsoft365");
        saved.GetProperty("needsConfirmation").GetBoolean().ShouldBeTrue();
        saved.GetProperty("isConfirmed").GetBoolean().ShouldBeFalse();
        saved.GetProperty("canSend").GetBoolean().ShouldBeFalse();
        saved.StringProperty("problem").ShouldNotBeNull().ShouldContain("confirmed");
        using (var refused = await person.IdentityPostAsync($"{Account}/test"))
        {
            (await refused.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.sender_not_configured");
        }

        platform.Delivery.All.ShouldBeEmpty("nothing is sent as an address that is not proved");

        // The code goes to the address itself, by the system's own route; asking again at once is too soon.
        using (var asked = await person.IdentityPostAsync($"{Account}/code"))
        {
            asked.StatusCode.ShouldBe(HttpStatusCode.NoContent, await asked.Content.ReadAsStringAsync(Ct));
        }

        var code = await CodeSentToAsync(address);
        using (var again = await person.IdentityPostAsync($"{Account}/code"))
        {
            (await again.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.code_too_soon");
        }

        // A wrong code is refused and counted; the right one proves the address.
        var wrong = code == "000000" ? "111111" : "000000";
        using (var no = await person.IdentityPostAsync($"{Account}/confirm", new { code = wrong }))
        {
            (await no.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.code_wrong");
        }

        using var yes = await person.IdentityPostAsync($"{Account}/confirm", new { code });
        yes.StatusCode.ShouldBe(HttpStatusCode.OK, await yes.Content.ReadAsStringAsync(Ct));
        var confirmed = await yes.ReadJsonAsync();
        confirmed.GetProperty("isConfirmed").GetBoolean().ShouldBeTrue();
        confirmed.GetProperty("canSend").GetBoolean().ShouldBeTrue();

        // Now the system sends as the person, through Microsoft 365, and the copy is in their Sent Items.
        using var tested = await person.IdentityPostAsync($"{Account}/test");
        tested.StatusCode.ShouldBe(HttpStatusCode.NoContent, await tested.Content.ReadAsStringAsync(Ct));
        var delivered = platform.Delivery.From(address).ShouldHaveSingleItem();
        delivered.Route.Method.ShouldBe("microsoft365");
        delivered.Route.TenantId.ShouldBe("tenant-of-the-tests");
        delivered.Route.ClientId.ShouldBe("client-of-the-tests");
        delivered.Route.ClientSecret.ShouldBe("the-client-secret-1");
        delivered.Route.KeepCopy.ShouldBeTrue();

        // A different address is not the one that was proved.
        var moved = await SaveAsync(person, $"other-{address}", version: confirmed.GetProperty("version").GetInt64());
        moved.GetProperty("isConfirmed").GetBoolean().ShouldBeFalse();
        moved.GetProperty("canSend").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_code_cannot_be_guessed_five_wrong_tries_use_it_up_and_a_code_for_one_address_proves_nothing_for_another()
    {
        await SendThroughMicrosoft365Async();
        var (person, address) = await PersonAsync();
        await SaveAsync(person, address);
        (await person.IdentityPostAsync($"{Account}/code")).Dispose();
        var code = await CodeSentToAsync(address);
        var wrong = code == "000000" ? "111111" : "000000";

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            using var no = await person.IdentityPostAsync($"{Account}/confirm", new { code = wrong });
            (await no.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.code_wrong");
        }

        using (var last = await person.IdentityPostAsync($"{Account}/confirm", new { code = wrong }))
        {
            (await last.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.code_tries");
        }

        // The code is used up: even the right one no longer works.
        using (var late = await person.IdentityPostAsync($"{Account}/confirm", new { code }))
        {
            (await late.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.code_missing");
        }

        // A code asked for before the address changed proves nothing about the new one.
        var second = await Visitor.SignInAsync(platform);
        var secondAddress = $"{second.User.Username}@suppliers-office.example.test";
        await SaveAsync(second, secondAddress);
        (await second.IdentityPostAsync($"{Account}/code")).Dispose();
        var secondCode = await CodeSentToAsync(secondAddress);
        var current = await (await second.IdentityGetAsync(Account)).ReadJsonAsync();
        await SaveAsync(second, $"changed-{secondAddress}", version: current.GetProperty("version").GetInt64());
        using var oldCode = await second.IdentityPostAsync($"{Account}/confirm", new { code = secondCode });
        (await oldCode.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.code_missing");
    }

    [Fact]
    public async Task A_code_is_not_needed_where_the_organization_sends_through_a_mail_server_and_the_confirmation_endpoints_say_so()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();
        await SaveAsync(person, address, Password);

        using var response = await person.IdentityPostAsync($"{Account}/code");

        (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.confirmation_not_needed");
    }

    [Fact]
    public async Task Somebody_who_is_not_signed_in_has_no_mail()
    {
        using var client = platform.Identity.CreateClient();

        using var read = await client.GetAsync(Account, Ct);
        using var write = await client.PutAsJsonAsync(Account, Settings("a@example.test"), Ct);

        read.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        write.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_internal_send_sends_as_the_person_with_the_files_and_a_repeat_of_the_same_request_sends_nothing_again()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();
        await SaveAsync(person, address, Password);
        var sheet = new byte[] { 1, 2, 3, 4, 5 };
        var requestId = $"test-{Guid.NewGuid():N}";
        var body = Mail(
            person.User.Id,
            requestId,
            cc: ["contact@supplier-office.example.test"],
            attachments: [new { fileName = "enquiry.xlsx", contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", contentBase64 = Convert.ToBase64String(sheet) }]);

        using var first = await InternalSendAsync(body);
        first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync(Ct));
        (await first.ReadJsonAsync()).StringProperty("outcome").ShouldBe(MailOutcomes.Sent);

        var delivered = platform.Delivery.From(address).ShouldHaveSingleItem();
        delivered.Route.Username.ShouldBe(address);
        delivered.Message.To.ShouldBe("buyer@supplier-office.example.test");
        delivered.Message.Cc.ShouldBe(["contact@supplier-office.example.test"]);
        delivered.Message.Subject.ShouldBe("Request for quotation RFQ-26-00001");
        delivered.Message.Attachments.ShouldHaveSingleItem().Content.ShouldBe(sheet);

        using var repeat = await InternalSendAsync(body);
        repeat.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await repeat.ReadJsonAsync()).StringProperty("outcome").ShouldBe(MailOutcomes.AlreadySent);
        platform.Delivery.From(address).Count.ShouldBe(1, "the same request id never sends twice");

        // Another request id is another mail.
        using var other = await InternalSendAsync(Mail(person.User.Id, $"test-{Guid.NewGuid():N}"));
        (await other.ReadJsonAsync()).StringProperty("outcome").ShouldBe(MailOutcomes.Sent);
        platform.Delivery.From(address).Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_refusal_by_the_mail_service_is_told_without_the_address_and_the_same_request_can_be_tried_again()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();
        await SaveAsync(person, address, Password);
        var requestId = $"test-{Guid.NewGuid():N}";

        platform.Delivery.Refuse("550 5.1.1 <buyer@supplier-office.example.test> user unknown");
        using var refused = await InternalSendAsync(Mail(person.User.Id, requestId));
        var failure = await refused.ReadJsonAsync();
        failure.StringProperty("code").ShouldBe("mail.delivery_failed");
        var words = failure.StringProperty("detail") ?? failure.StringProperty("message") ?? failure.ToString();
        words.ShouldContain("user unknown");
        words.ShouldNotContain("supplier-office.example.test", Case.Insensitive, "a mail server's answer repeats the address, and that is not repeated here");
        platform.Delivery.All.ShouldBeEmpty();

        // A request that failed may be made again.
        platform.Delivery.Reset();
        using var again = await InternalSendAsync(Mail(person.User.Id, requestId));
        (await again.ReadJsonAsync()).StringProperty("outcome").ShouldBe(MailOutcomes.Sent);
        platform.Delivery.From(address).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Two_requests_for_the_same_mail_at_once_send_it_once()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();
        await SaveAsync(person, address, Password);
        var body = Mail(person.User.Id, $"test-{Guid.NewGuid():N}");

        platform.Delivery.TakeTime(TimeSpan.FromMilliseconds(600));
        var first = InternalSendAsync(body);
        await Task.Delay(200, Ct);
        using var second = await InternalSendAsync(body);
        using var firstDone = await first;

        (await firstDone.ReadJsonAsync()).StringProperty("outcome").ShouldBe(MailOutcomes.Sent);
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await second.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.in_progress");
        platform.Delivery.From(address).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_send_for_somebody_who_has_not_set_up_their_mail_is_refused_and_nothing_goes()
    {
        await SendThroughAMailServerAsync();
        var (person, _) = await PersonAsync();

        using var response = await InternalSendAsync(Mail(person.User.Id, $"test-{Guid.NewGuid():N}"));

        (await response.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.sender_not_configured");
        platform.Delivery.All.ShouldBeEmpty();

        using var nobody = await InternalSendAsync(Mail(long.MaxValue - 7, $"test-{Guid.NewGuid():N}"));
        (await nobody.ReadJsonAsync()).StringProperty("code").ShouldBe("mail.sender_not_configured");
    }

    [Fact]
    public async Task The_internal_send_judges_what_it_is_given()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();
        await SaveAsync(person, address, Password);
        var sheet = Convert.ToBase64String(new byte[10]);

        (string Name, object Body)[] refused =
        [
            ("a subject over two lines", Mail(person.User.Id, "r-1", subject: "Quote\r\nBcc: someone@example.test")),
            ("no subject", Mail(person.User.Id, "r-2", subject: string.Empty)),
            ("a recipient that is not an address", Mail(person.User.Id, "r-3", to: "nobody")),
            ("a copy that is not an address", Mail(person.User.Id, "r-4", cc: ["fine@example.test", "nope"])),
            ("a request id with spaces", Mail(person.User.Id, "has space")),
            ("a file of a kind that is not sent", Mail(person.User.Id, "r-5", attachments: [new { fileName = "a.exe", contentType = "application/x-msdownload", contentBase64 = sheet }])),
            ("a file name with a folder in it", Mail(person.User.Id, "r-6", attachments: [new { fileName = "../a.pdf", contentType = "application/pdf", contentBase64 = sheet }])),
            ("a file that is not base64", Mail(person.User.Id, "r-7", attachments: [new { fileName = "a.pdf", contentType = "application/pdf", contentBase64 = "***" }])),
            ("files too big for one email", Mail(person.User.Id, "r-8", attachments: [new { fileName = "a.pdf", contentType = "application/pdf", contentBase64 = Convert.ToBase64String(new byte[MailLimits.MaxAttachmentBytes + 1]) }])),
        ];

        foreach (var (name, body) in refused)
        {
            using var response = await InternalSendAsync(body);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{name}: {await response.Content.ReadAsStringAsync(Ct)}");
        }

        platform.Delivery.All.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_internal_send_is_only_on_the_internal_port_and_only_with_the_key()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();
        await SaveAsync(person, address, Password);
        var body = Mail(person.User.Id, $"test-{Guid.NewGuid():N}");

        using var publicPort = await InternalSendAsync(body, port: "7101");
        using var noKey = await InternalSendAsync(body, key: null);
        using var wrongKey = await InternalSendAsync(body, key: "not-the-key");

        publicPort.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        noKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        wrongKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        platform.Delivery.All.ShouldBeEmpty();
    }

    // --- a mail server of their own (docs/adr/0054) ---

    private static object OwnServer(
        string address,
        string? host = "smtp.example.test",
        int port = 587,
        bool useTls = true,
        string? password = null,
        string? username = null,
        long? version = null,
        string? name = null) => new { address, senderName = name, username, password, version, ownServer = true, host, port, useTls };

    private static async Task<JsonElement> SaveOwnAsync(Visitor person, object body)
    {
        using var response = await person.IdentityPutAsync(Account, body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    [Fact]
    public async Task A_person_can_send_through_a_mail_server_of_their_own_whatever_the_organization_does()
    {
        // The organization has set nothing up: the person's own server is all it takes.
        var (person, address) = await PersonAsync();

        using var saved = await person.IdentityPutAsync(Account, OwnServer(address, "SMTP.Example.Test", 587, true, Password, name: "Sales desk"));
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        (await saved.Content.ReadAsStringAsync(Ct)).ShouldNotContain(Password, Case.Sensitive);
        var view = await saved.ReadJsonAsync();
        view.StringProperty("mode").ShouldBe("own");
        view.StringProperty("organizationMode").ShouldBe("none");
        view.GetProperty("ownServer").GetBoolean().ShouldBeTrue();
        view.StringProperty("host").ShouldBe("smtp.example.test", "the name of a server is kept in lower case");
        view.GetProperty("port").GetInt32().ShouldBe(587);
        view.GetProperty("useTls").GetBoolean().ShouldBeTrue();
        view.GetProperty("hasPassword").GetBoolean().ShouldBeTrue();
        view.GetProperty("needsConfirmation").GetBoolean().ShouldBeFalse("a server of their own proves who they are by letting them in");
        view.GetProperty("canSend").GetBoolean().ShouldBeTrue();

        using var tested = await person.IdentityPostAsync($"{Account}/test");
        tested.StatusCode.ShouldBe(HttpStatusCode.NoContent, await tested.Content.ReadAsStringAsync(Ct));
        var delivered = platform.Delivery.From(address).ShouldHaveSingleItem();
        delivered.Route.Method.ShouldBe("smtp");
        delivered.Route.Host.ShouldBe("smtp.example.test");
        delivered.Route.Port.ShouldBe(587);
        delivered.Route.UseTls.ShouldBeTrue();
        delivered.Route.Username.ShouldBe(address);
        delivered.Route.Password.ShouldBe(Password);
        delivered.Route.SenderName.ShouldBe("Sales desk");
        delivered.Route.KeepCopy.ShouldBeTrue("SMTP files nothing, so the person is sent a copy");
        delivered.Route.ChosenByPerson.ShouldBeTrue("a server the person named is judged again where it is connected to");
    }

    [Fact]
    public async Task A_server_of_their_own_is_used_instead_of_the_organizations_and_choosing_the_organizations_way_again_keeps_what_was_named()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();

        var own = await SaveOwnAsync(person, OwnServer(address, "mail.personal-provider.test", 2525, true, Password, username: "me-at-provider"));
        own.StringProperty("mode").ShouldBe("own");
        own.StringProperty("organizationMode").ShouldBe("smtp", "the organization's way is still told, for the person to choose again");
        using (var tested = await person.IdentityPostAsync($"{Account}/test"))
        {
            tested.StatusCode.ShouldBe(HttpStatusCode.NoContent, await tested.Content.ReadAsStringAsync(Ct));
        }

        var route = platform.Delivery.From(address).ShouldHaveSingleItem().Route;
        route.Host.ShouldBe("mail.personal-provider.test", "not the organization's smtp.example.test");
        route.Port.ShouldBe(2525);
        route.Username.ShouldBe("me-at-provider");

        // Back to the organization's way: its server is used again, and a password that was given for another place is not carried over to it.
        using var back = await person.IdentityPutAsync(Account, Settings(address, version: own.GetProperty("version").GetInt64()));
        back.StatusCode.ShouldBe(HttpStatusCode.OK, await back.Content.ReadAsStringAsync(Ct));
        var organizations = await back.ReadJsonAsync();
        organizations.StringProperty("mode").ShouldBe("smtp");
        organizations.GetProperty("ownServer").GetBoolean().ShouldBeFalse();
        organizations.GetProperty("hasPassword").GetBoolean().ShouldBeFalse("the password was given for the server of their own");
        organizations.GetProperty("canSend").GetBoolean().ShouldBeFalse();
        organizations.StringProperty("host").ShouldBe("mail.personal-provider.test", "what was named is kept, so that choosing it again does not ask for it again");
        organizations.GetProperty("port").GetInt32().ShouldBe(2525);

        var again = await SaveOwnAsync(person, OwnServer(address, "mail.personal-provider.test", 2525, true, Password, username: "me-at-provider", version: organizations.GetProperty("version").GetInt64()));
        again.StringProperty("mode").ShouldBe("own");
    }

    [Fact]
    public async Task A_saved_password_is_kept_only_while_mail_still_goes_to_the_same_place()
    {
        var (person, address) = await PersonAsync();
        var first = await SaveOwnAsync(person, OwnServer(address, "smtp.example.test", 587, true, Password, username: "mailbox-1"));

        // Nothing typed, nothing about the place changed: the password is kept.
        var kept = await SaveOwnAsync(person, OwnServer(address, "SMTP.EXAMPLE.TEST", 587, true, username: "mailbox-1", name: "Desk", version: first.GetProperty("version").GetInt64()));
        kept.GetProperty("hasPassword").GetBoolean().ShouldBeTrue();
        kept.GetProperty("canSend").GetBoolean().ShouldBeTrue();

        // Another server, another port or another user name: the password would go somewhere its owner did not just choose, so it has to be typed again.
        var version = kept.GetProperty("version").GetInt64();
        foreach (var moved in new[]
        {
            OwnServer(address, "smtp.other.test", 587, true, username: "mailbox-1", version: version),
            OwnServer(address, "smtp.example.test", 2525, true, username: "mailbox-1", version: version),
            OwnServer(address, "smtp.example.test", 587, true, username: "mailbox-2", version: version),
            OwnServer(address, "smtp.example.test", 587, true, version: version),
        })
        {
            using var refused = await person.IdentityPutAsync(Account, moved);
            refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await refused.Content.ReadAsStringAsync(Ct));
            (await refused.ReadJsonAsync()).GetProperty("errors").TryGetProperty("password", out _).ShouldBeTrue();
        }

        // None of that changed what is saved.
        var unchanged = await (await person.IdentityGetAsync(Account)).ReadJsonAsync();
        unchanged.StringProperty("host").ShouldBe("smtp.example.test");
        unchanged.GetProperty("hasPassword").GetBoolean().ShouldBeTrue();
        unchanged.GetProperty("version").GetInt64().ShouldBe(version);

        // Typed again, it goes to the new place.
        var moved2 = await SaveOwnAsync(person, OwnServer(address, "smtp.other.test", 587, true, "the-other-password-2", "mailbox-1", version));
        moved2.StringProperty("host").ShouldBe("smtp.other.test");
        moved2.GetProperty("canSend").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_mail_server_of_their_own_must_be_a_mail_server_on_the_public_internet()
    {
        var (person, address) = await PersonAsync();
        var refusals = new (string Field, object Body)[]
        {
            ("host", OwnServer(address, "localhost", 587, true, Password)),
            ("host", OwnServer(address, "127.0.0.1", 587, true, Password)),
            ("host", OwnServer(address, "127.1", 587, true, Password)),
            ("host", OwnServer(address, "2130706433", 587, true, Password)),
            ("host", OwnServer(address, "10.0.0.5", 587, true, Password)),
            ("host", OwnServer(address, "192.168.1.20", 587, true, Password)),
            ("host", OwnServer(address, "169.254.169.254", 587, true, Password)),
            ("host", OwnServer(address, "[::1]", 587, true, Password)),
            ("host", OwnServer(address, "::ffff:10.0.0.5", 587, true, Password)),
            ("host", OwnServer(address, "mailserver", 587, true, Password)),
            ("host", OwnServer(address, "mail.office.internal", 587, true, Password)),
            ("host", OwnServer(address, "printer.local", 587, true, Password)),
            ("host", OwnServer(address, string.Empty, 587, true, Password)),
            ("host", OwnServer(address, "smtp.example.test:25", 587, true, Password)),
            ("host", OwnServer(address, "user@smtp.example.test", 587, true, Password)),
            ("host", OwnServer(address, "smtp.example.test/path", 587, true, Password)),
            ("port", OwnServer(address, "smtp.example.test", 5432, true, Password)),
            ("port", OwnServer(address, "smtp.example.test", 22, true, Password)),
            ("port", OwnServer(address, "smtp.example.test", 443, true, Password)),
            ("port", OwnServer(address, "smtp.example.test", 0, true, Password)),
            ("port", OwnServer(address, "smtp.example.test", 70000, true, Password)),
            ("useTls", OwnServer(address, "smtp.example.test", 587, false, Password)),
        };

        foreach (var (field, body) in refusals)
        {
            using var response = await person.IdentityPutAsync(Account, body);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{field}: {JsonSerializer.Serialize(body)}");
            (await response.ReadJsonAsync()).GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue($"{field} is what is said to be wrong in {JsonSerializer.Serialize(body)}");
        }

        // Nothing was saved and nothing is sent.
        var view = await (await person.IdentityGetAsync(Account)).ReadJsonAsync();
        view.GetProperty("version").ValueKind.ShouldBe(JsonValueKind.Null);
        platform.Delivery.All.ShouldBeEmpty();
    }

    [Fact]
    public async Task What_is_said_of_a_server_of_their_own_is_taken_only_while_they_use_it()
    {
        var (person, address) = await PersonAsync();
        var own = await SaveOwnAsync(person, OwnServer(address, "smtp.example.test", 587, true, Password));

        // Not using it: whatever the form carries about a server is ignored, even what would be refused if it were used.
        using var plain = await person.IdentityPutAsync(
            Account,
            new { address, senderName = (string?)null, username = (string?)null, password = (string?)null, version = own.GetProperty("version").GetInt64(), ownServer = false, host = "localhost", port = 22, useTls = false });
        plain.StatusCode.ShouldBe(HttpStatusCode.OK, await plain.Content.ReadAsStringAsync(Ct));
        var view = await plain.ReadJsonAsync();
        view.GetProperty("ownServer").GetBoolean().ShouldBeFalse();
        view.StringProperty("host").ShouldBe("smtp.example.test");
        view.GetProperty("port").GetInt32().ShouldBe(587);
        view.GetProperty("useTls").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task The_internal_send_goes_through_the_server_of_their_own_and_not_the_organizations()
    {
        await SendThroughAMailServerAsync();
        var (person, address) = await PersonAsync();

        // First through the organization's server, then the person names their own: what another service sends as them follows.
        using var plain = await person.IdentityPutAsync(Account, Settings(address, Password));
        var organizations = await plain.ReadJsonAsync();
        var mine = await SaveOwnAsync(person, OwnServer(address, "mail.personal-provider.test", 587, true, Password, version: organizations.GetProperty("version").GetInt64()));
        mine.GetProperty("canSend").GetBoolean().ShouldBeTrue();

        using var sent = await InternalSendAsync(Mail(person.User.Id, $"test-{Guid.NewGuid():N}"));
        sent.StatusCode.ShouldBe(HttpStatusCode.OK, await sent.Content.ReadAsStringAsync(Ct));
        var delivered = platform.Delivery.From(address).ShouldHaveSingleItem();
        delivered.Route.Host.ShouldBe("mail.personal-provider.test");
        delivered.Route.ChosenByPerson.ShouldBeTrue();
        delivered.Message.To.ShouldBe("buyer@supplier-office.example.test");
    }
}
