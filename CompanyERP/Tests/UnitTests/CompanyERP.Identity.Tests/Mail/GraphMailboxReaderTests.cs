using System.Net;
using System.Text;
using System.Text.Json;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.Identity.Infrastructure.Email;

namespace CompanyERP.Identity.Tests.Mail;

/// <summary>Reading the organization's mailbox in Microsoft 365 (docs/adr/0066), against answers written here: what is asked for, in what order it is given, and what is said when Microsoft says no.</summary>
public sealed class GraphMailboxReaderTests
{
    private const string Mailbox = "office+rfq@company.example";

    private static readonly DateTimeOffset Since = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static MailRoute Route { get; } = new(
        MailMethods.Microsoft365,
        Mailbox,
        "The company",
        Host: null,
        Port: 0,
        UseTls: false,
        Username: null,
        Password: null,
        TenantId: "the-tenant",
        ClientId: "the-application",
        ClientSecret: "the-secret-of-the-tests");

    private static Task<IMailboxSession> OpenAsync(MicrosoftGraphStub microsoft) => new GraphMailboxReader(microsoft).OpenAsync(Route, Ct);

    private static async Task<MailboxListing> ListAsync(MicrosoftGraphStub microsoft, int max = 20, params string[] known) =>
        await (await OpenAsync(microsoft)).ListAsync(Since, known.Contains, max, Ct);

    /// <summary>One mail in a list.</summary>
    private static object Listed(string id, int minute, string folder = "inbox", bool draft = false, string? messageId = null) => new
    {
        id,
        internetMessageId = messageId ?? $"<{id}@mail.example>",
        receivedDateTime = Since.AddMinutes(minute),
        parentFolderId = folder,
        isDraft = draft,
    };

    private static string List(string? next, params object[] mails)
    {
        var page = new Dictionary<string, object> { ["value"] = mails };
        if (next is not null)
        {
            page["@odata.nextLink"] = next;
        }

        return JsonSerializer.Serialize(page);
    }

    private static string List(params object[] mails) => List(null, mails);

    // --- listing ---

    [Fact]
    public async Task It_signs_in_as_the_application_and_asks_for_what_came_since_the_moment_the_junk_folder_included()
    {
        var microsoft = new MicrosoftGraphStub().Otherwise();

        var found = await ListAsync(microsoft);

        found.Entries.ShouldBeEmpty();
        found.HasMore.ShouldBeFalse();

        var signIn = microsoft.Requests[0];
        signIn.Method.ShouldBe(HttpMethod.Post);
        signIn.Host.ShouldBe("login.microsoftonline.com");
        signIn.Path.ShouldBe("/the-tenant/oauth2/v2.0/token");
        signIn.Body.ShouldNotBeNull().ShouldContain("grant_type=client_credentials");

        // It only ever asks: nothing is marked, moved or deleted.
        microsoft.OfMailbox.ShouldAllBe(request => request.Method == HttpMethod.Get && request.Authorization == $"Bearer {MicrosoftGraphStub.Token}");
        var lists = microsoft.OfMailbox.Where(request => request.Path.Contains("$filter", StringComparison.Ordinal)).ToList();
        lists.Select(request => request.Path.Split('?')[0]).ShouldBe([$"/v1.0/users/{Mailbox}/messages", $"/v1.0/users/{Mailbox}/mailFolders/junkemail/messages"]);
        lists.ShouldAllBe(request => request.Path.Contains("$filter=receivedDateTime ge 2026-12-22T08:00:00Z&$orderby=receivedDateTime asc", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_mails_come_oldest_first_whichever_folder_they_lie_in()
    {
        var microsoft = new MicrosoftGraphStub()
            .On("/mailFolders/junkemail/messages", List(Listed("junk", 2)))
            .On("/messages?", List(Listed("first", 1), Listed("sent", 3, folder: "sent-folder"), Listed("last", 4)))
            .Otherwise();

        var found = await ListAsync(microsoft);

        found.Entries.Select(entry => (entry.Id, entry.IsSent, entry.IsJunk)).ShouldBe([("first", false, false), ("junk", false, true), ("sent", true, false), ("last", false, false)]);
        found.Entries[0].MessageId.ShouldBe("<first@mail.example>");
        found.Entries[0].At.ShouldBe(Since.AddMinutes(1));
        found.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task What_is_known_already_and_what_nobody_has_sent_yet_are_passed_over()
    {
        var microsoft = new MicrosoftGraphStub()
            .On("/messages?", List(Listed("known", 1), Listed("draft", 2, draft: true), Listed("new", 3)))
            .Otherwise();

        var found = await ListAsync(microsoft, max: 1, known: "<known@mail.example>");

        found.Entries.ShouldHaveSingleItem().Id.ShouldBe("new");
        found.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task A_mail_without_a_message_id_is_known_by_the_one_the_mail_service_gives_it()
    {
        var microsoft = new MicrosoftGraphStub()
            .On("/messages?", """{ "value": [ { "id": "odd", "receivedDateTime": "2026-12-22T08:01:00Z" } ] }""")
            .Otherwise();

        (await ListAsync(microsoft)).Entries.ShouldHaveSingleItem().MessageId.ShouldBe("odd");
    }

    [Fact]
    public async Task The_next_page_is_followed_and_what_does_not_fit_is_said_to_be_there()
    {
        const string Next = "https://graph.microsoft.com/v1.0/users/x/messages?$skiptoken=2";
        var microsoft = new MicrosoftGraphStub()
            .On("$skiptoken=2", List(Listed("third", 3), Listed("fourth", 4)))
            .On("/messages?$filter", List(Next, Listed("first", 1), Listed("second", 2)))
            .Otherwise();

        var three = await ListAsync(microsoft, max: 3);
        three.Entries.Select(entry => entry.Id).ShouldBe(["first", "second", "third"]);
        three.HasMore.ShouldBeTrue();

        var all = await ListAsync(microsoft, max: 4);
        all.Entries.Select(entry => entry.Id).ShouldBe(["first", "second", "third", "fourth"]);
        all.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task The_token_goes_nowhere_but_to_Microsoft_whatever_an_answer_says()
    {
        var microsoft = new MicrosoftGraphStub()
            .On("/messages?$filter", List("https://graph.microsoft.com.attacker.example/v1.0/users/x/messages", Listed("first", 1)))
            .Otherwise();

        await Should.ThrowAsync<MailboxReadException>(() => ListAsync(microsoft));

        microsoft.Requests.ShouldAllBe(request => request.Host == "graph.microsoft.com" || request.Host == "login.microsoftonline.com");
    }

    [Fact]
    public async Task A_mail_the_mailbox_also_sent_to_itself_is_there_once_as_the_one_that_was_sent()
    {
        var microsoft = new MicrosoftGraphStub()
            .On("/messages?$filter", List(Listed("came-back", 1, messageId: "<same@mail.example>"), Listed("was-sent", 1, folder: "sent-folder", messageId: "<same@mail.example>")))
            .Otherwise();

        var only = (await ListAsync(microsoft)).Entries.ShouldHaveSingleItem();

        only.Id.ShouldBe("was-sent");
        only.IsSent.ShouldBeTrue();
    }

    [Fact]
    public async Task Where_one_list_goes_on_nothing_later_is_taken_from_the_other_so_that_nothing_is_passed_by()
    {
        // The first two of the inbox are the same mail, so there would be room for a third: but between it and the junk mail lies one that was not listed.
        var microsoft = new MicrosoftGraphStub()
            .On("/mailFolders/junkemail/messages", List(Listed("junk", 9)))
            .On("/messages?$filter", List(Listed("sent", 1, folder: "sent-folder", messageId: "<same@mail.example>"), Listed("copy", 2, messageId: "<same@mail.example>"), Listed("not-listed-yet", 5)))
            .Otherwise();

        var found = await ListAsync(microsoft, max: 2);

        found.Entries.ShouldHaveSingleItem().Id.ShouldBe("sent");
        found.HasMore.ShouldBeTrue();
    }

    // --- opening ---

    private static MailboxEntry Entry(string id) => new(id, $"<{id}@mail.example>", Since, IsSent: false, IsJunk: false);

    [Fact]
    public async Task A_mail_is_opened_as_plain_text_with_its_head_and_what_hangs_on_it()
    {
        var microsoft = new MicrosoftGraphStub()
            .On("/messages/AAMk=/attachments?", """
                { "value": [
                  { "@odata.type": "#microsoft.graph.fileAttachment", "id": "f1", "name": " Quotation.xlsx ", "contentType": "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "size": 12345, "isInline": false },
                  { "@odata.type": "#microsoft.graph.fileAttachment", "id": "f2", "name": "logo.png", "contentType": "image/png", "size": 800, "isInline": true },
                  { "@odata.type": "#microsoft.graph.itemAttachment", "id": "f3", "name": "Your enquiry", "contentType": null, "size": 4000, "isInline": false },
                  { "@odata.type": "#microsoft.graph.referenceAttachment", "id": "f4", "name": null, "contentType": null, "size": 0, "isInline": false }
                ] }
                """)
            .On("/messages/AAMk=?", """
                {
                  "subject": "RE: Enquiry for RFQ-26-00012 [Ref 10482]",
                  "from": { "emailAddress": { "name": "Sales", "address": "sales@supplier.example" } },
                  "sender": { "emailAddress": { "name": "Somebody else", "address": "other@supplier.example" } },
                  "toRecipients": [ { "emailAddress": { "name": "Office", "address": "office@company.example" } } ],
                  "ccRecipients": [ { "emailAddress": { "address": "copy@company.example" } }, { } ],
                  "body": { "contentType": "text", "content": "Please find our offer." },
                  "internetMessageHeaders": [ { "name": "Received", "value": "from somewhere" }, { "name": "Auto-Submitted", "value": "no" } ]
                }
                """)
            .Otherwise();

        var mail = await (await OpenAsync(microsoft)).ReadAsync(Entry("AAMk="), Ct);

        mail.ShouldNotBeNull();
        mail.Subject.ShouldBe("RE: Enquiry for RFQ-26-00012 [Ref 10482]");
        (mail.FromName, mail.FromAddress).ShouldBe(("Sales", "sales@supplier.example"));
        mail.Recipients.ShouldBe(["office@company.example", "copy@company.example"]);
        mail.Text.ShouldBe("Please find our offer.");
        mail.TextIsCut.ShouldBeFalse();
        mail.Headers.ShouldBe([new MailHeader("Received", "from somewhere"), new MailHeader("Auto-Submitted", "no")]);
        mail.Attachments.Select(file => (file.Id, file.Name, file.IsInline, file.Kind)).ShouldBe(
        [
            ("f1", "Quotation.xlsx", false, MailboxAttachmentKinds.File),
            ("f2", "logo.png", true, MailboxAttachmentKinds.File),
            ("f3", "Your enquiry", false, MailboxAttachmentKinds.Mail),
            ("f4", "attachment", false, MailboxAttachmentKinds.Link),
        ]);

        // The text is asked for as plain text, and by an id that stays the same when somebody moves the mail.
        microsoft.OfMailbox.Last().Prefer.ShouldBe("outlook.body-content-type=\"text\", IdType=\"ImmutableId\"");
        mail.ToString().ShouldNotContain("supplier.example", Case.Insensitive, "what a mail says never reaches a log");
    }

    [Fact]
    public async Task What_a_mail_does_not_have_is_left_empty_and_a_very_long_text_is_cut()
    {
        var microsoft = new MicrosoftGraphStub()
            .On("/messages/bare/attachments?", """{ "value": [] }""")
            .On("/messages/bare?", $$"""{ "sender": { "emailAddress": { "address": "sales@supplier.example" } }, "body": { "content": "{{new string('a', MailboxLimits.MaxText + 1)}}" } }""")
            .Otherwise();

        var mail = await (await OpenAsync(microsoft)).ReadAsync(Entry("bare"), Ct);

        mail.ShouldNotBeNull();
        mail.Subject.ShouldBeEmpty();
        (mail.FromName, mail.FromAddress).ShouldBe((null, "sales@supplier.example"));
        mail.Recipients.ShouldBeEmpty();
        mail.Headers.ShouldBeEmpty();
        mail.Attachments.ShouldBeEmpty();
        mail.Text.Length.ShouldBe(MailboxLimits.MaxText);
        mail.TextIsCut.ShouldBeTrue();
    }

    [Fact]
    public async Task A_mail_that_has_gone_meanwhile_is_nothing() =>
        (await (await OpenAsync(new MicrosoftGraphStub().Otherwise())).ReadAsync(Entry("gone"), Ct)).ShouldBeNull();

    /// <summary>A page of what hangs on a mail.</summary>
    private static string Files(string? next, int from, int count)
    {
        var page = new Dictionary<string, object> { ["value"] = Enumerable.Range(from, count).Select(at => new { id = $"f{at}", name = $"{at}.pdf" }) };
        if (next is not null)
        {
            page["@odata.nextLink"] = next;
        }

        return JsonSerializer.Serialize(page);
    }

    [Fact]
    public async Task What_hangs_on_a_mail_is_followed_from_page_to_page_up_to_as_many_as_are_told_of()
    {
        const string Mail = "https://graph.microsoft.com/v1.0/users/x/messages/many/attachments";
        var microsoft = new MicrosoftGraphStub()
            .On("$skip=60", Files($"{Mail}?$skip=120", 60, 60))
            .On("/messages/many/attachments?$select", Files($"{Mail}?$skip=60", 0, 60))
            .On("/messages/many?", "{ }")
            .Otherwise();

        var mail = await (await OpenAsync(microsoft)).ReadAsync(Entry("many"), Ct);

        mail.ShouldNotBeNull().Attachments.Select(file => file.Name).ShouldBe(Enumerable.Range(0, 120).Select(at => $"{at}.pdf"));
        microsoft.OfMailbox.ShouldNotContain(request => request.Path.Contains("$skip=120", StringComparison.Ordinal), "there are as many as anybody is told of");
    }

    [Fact]
    public async Task The_next_page_of_what_hangs_on_a_mail_is_Microsofts_too()
    {
        var microsoft = new MicrosoftGraphStub()
            .On("/messages/odd/attachments?", Files("https://attacker.example/v1.0/", 0, 1))
            .On("/messages/odd?", "{ }")
            .Otherwise();

        var session = await OpenAsync(microsoft);
        (await Should.ThrowAsync<MailboxReadException>(() => session.ReadAsync(Entry("odd"), Ct))).IsGeneral.ShouldBeFalse();
        microsoft.Requests.ShouldAllBe(request => request.Host == "graph.microsoft.com" || request.Host == "login.microsoftonline.com");
    }

    // --- files ---

    private static Func<HttpResponseMessage> Bytes(int size, bool saysHowLong = true) => () =>
    {
        HttpContent content = saysHowLong ? new ByteArrayContent(new byte[size]) : new StreamContent(new Unmeasured(new byte[size]));
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    };

    [Theory]
    [InlineData(100, true, true)]
    [InlineData(100, false, true)]
    [InlineData(101, true, false)]
    [InlineData(101, false, false)]
    public async Task A_file_is_read_as_it_came_unless_it_is_too_large(int size, bool saysHowLong, bool isRead)
    {
        var microsoft = new MicrosoftGraphStub().On("/messages/m/attachments/f/$value", Bytes(size, saysHowLong)).Otherwise();

        var content = await (await OpenAsync(microsoft)).ReadAttachmentAsync("m", "f", limit: 100, Ct);

        (content?.Length).ShouldBe(isRead ? size : null);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.MethodNotAllowed)]
    public async Task A_file_that_has_gone_or_is_only_a_link_has_no_bytes(HttpStatusCode status)
    {
        var microsoft = new MicrosoftGraphStub().On("/$value", """{ "error": { "message": "no" } }""", status).Otherwise();

        (await (await OpenAsync(microsoft)).ReadAttachmentAsync("m", "f", 100, Ct)).ShouldBeNull();
    }

    // --- when Microsoft says no ---

    [Fact]
    public async Task A_refused_sign_in_says_what_to_look_at_and_never_the_secret()
    {
        var microsoft = new MicrosoftGraphStub().On(
            "/oauth2/v2.0/token",
            """{ "error": "invalid_client", "error_description": "AADSTS7000222: The provided client secret keys are expired.\r\nTrace ID: 1" }""",
            HttpStatusCode.Unauthorized);

        var refused = await Should.ThrowAsync<MailboxReadException>(() => OpenAsync(microsoft));

        refused.Message.ShouldBe("Microsoft refused the sign-in. Check the tenant ID, client ID and client secret. (401) AADSTS7000222: The provided client secret keys are expired.");
        refused.Message.ShouldNotContain(Route.ClientSecret!);
        microsoft.OfMailbox.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "Check that the app registration has the application permission Mail.Read with admin consent, and that it covers this mailbox. (403) Access is denied.")]
    [InlineData(HttpStatusCode.NotFound, "Microsoft 365 does not know the mailbox. Check the sender address. (404) Access is denied.")]
    [InlineData(HttpStatusCode.TooManyRequests, "Microsoft 365 asks to be left alone for a moment. (429) Access is denied.")]
    [InlineData(HttpStatusCode.InternalServerError, "Microsoft 365 could not answer. (500) Access is denied.")]
    public async Task A_refused_list_says_why(HttpStatusCode status, string words)
    {
        var microsoft = new MicrosoftGraphStub().On("/messages?$filter", """{ "error": { "code": "ErrorAccessDenied", "message": "Access is denied." } }""", status).Otherwise();

        (await Should.ThrowAsync<MailboxReadException>(() => ListAsync(microsoft))).Message.ShouldEndWith(words);
    }

    [Fact]
    public async Task An_answer_that_is_not_Microsofts_and_none_at_all_are_failures_in_plain_words()
    {
        var page = new MicrosoftGraphStub().On("/messages?$filter", "<html>A proxy says hello</html>").Otherwise();
        (await Should.ThrowAsync<MailboxReadException>(() => ListAsync(page))).Message.ShouldBe("Microsoft 365 gave an answer that cannot be read.");

        var nobody = new MicrosoftGraphStub().On("/messages?$filter", () => throw new HttpRequestException("Connection refused (graph.microsoft.com:443)")).Otherwise();
        (await Should.ThrowAsync<MailboxReadException>(() => ListAsync(nobody))).Message.ShouldBe("Microsoft 365 could not be reached.");

        var notJson = new MicrosoftGraphStub().On("/oauth2/v2.0/token", () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
        (await Should.ThrowAsync<MailboxReadException>(() => OpenAsync(notJson))).Message.ShouldBe("Microsoft 365 gave an answer that cannot be read.");
    }

    /// <summary>Whether it is said to be the mailbox, or may be the one mail: only then do the others go on without it.</summary>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, true)]
    [InlineData(HttpStatusCode.Forbidden, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false)]
    [InlineData(HttpStatusCode.GatewayTimeout, false)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    public async Task A_mail_that_cannot_be_opened_says_whether_it_is_the_mailbox_or_the_mail(HttpStatusCode status, bool isGeneral)
    {
        foreach (var part in new[] { "/messages/m?", "/messages/m/attachments?" })
        {
            var microsoft = new MicrosoftGraphStub().On(part, """{ "error": { "message": "no" } }""", status).On("/messages/m?", "{ }").Otherwise();
            var session = await OpenAsync(microsoft);

            (await Should.ThrowAsync<MailboxReadException>(() => session.ReadAsync(Entry("m"), Ct))).IsGeneral.ShouldBe(isGeneral);
        }
    }

    [Theory]
    [InlineData(HttpRequestError.ConnectionError, true)]
    [InlineData(HttpRequestError.NameResolutionError, true)]
    [InlineData(HttpRequestError.SecureConnectionError, true)]
    [InlineData(HttpRequestError.ResponseEnded, false)]
    [InlineData(HttpRequestError.Unknown, false)]
    public async Task No_connection_is_the_mailbox_and_an_answer_that_breaks_off_may_be_the_mail(HttpRequestError error, bool isGeneral)
    {
        var microsoft = new MicrosoftGraphStub().On("/messages/m?", () => throw new HttpRequestException(error, "no")).Otherwise();
        var session = await OpenAsync(microsoft);

        (await Should.ThrowAsync<MailboxReadException>(() => session.ReadAsync(Entry("m"), Ct))).IsGeneral.ShouldBe(isGeneral);
    }

    [Fact]
    public async Task An_answer_that_cannot_be_read_may_be_the_mail()
    {
        var session = await OpenAsync(new MicrosoftGraphStub().On("/messages/m?", """{ "subject": """).Otherwise());

        (await Should.ThrowAsync<MailboxReadException>(() => session.ReadAsync(Entry("m"), Ct))).IsGeneral.ShouldBeFalse();
    }

    [Fact]
    public async Task Being_told_to_stop_is_not_a_failure_of_the_mailbox()
    {
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => new GraphMailboxReader(new MicrosoftGraphStub().Otherwise()).OpenAsync(Route, stop.Token));
    }

    /// <summary>Bytes that do not say how many they are, as when an answer comes in pieces.</summary>
    private sealed class Unmeasured(byte[] content) : Stream
    {
        private readonly MemoryStream _inner = new(content);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
