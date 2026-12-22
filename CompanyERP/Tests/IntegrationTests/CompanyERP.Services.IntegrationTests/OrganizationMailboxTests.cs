using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The organization's own mailbox as another service may use it (docs/adr/0066), over Identity's internal port: which one it is, sending as the organization, reading what has come to it, and the files of a
/// mail. Only with the services' key, never a secret in an answer, and of mail that is no business of an RFQ not a word.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class OrganizationMailboxTests(PlatformFixture platform) : IAsyncLifetime
{
    private const string Secret = "the-client-secret-for-the-tests-1";

    public ValueTask InitializeAsync() => ClearAsync();

    public ValueTask DisposeAsync() => ClearAsync();

    private async ValueTask ClearAsync()
    {
        await MailTestKit.ClearOrganizationAsync();
        platform.Delivery.Reset();
        platform.Mailbox.Reset();
    }

    private async Task<HttpResponseMessage> InternalAsync(
        HttpMethod method,
        string url,
        object? body = null,
        string? key = ServiceFactory<IdentityApi>.InternalKey,
        string port = "7201",
        CancellationToken? until = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add(LocalPortStartupFilter.HeaderName, port);
        if (key is not null)
        {
            request.Headers.Add("X-Internal-Api-Key", key);
        }

        using var client = platform.Identity.CreateClient();
        return await client.SendAsync(request, until ?? Ct);
    }

    private async Task<T> AnswerAsync<T>(HttpMethod method, string url, object? body = null)
    {
        using var response = await InternalAsync(method, url, body);
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        text.ShouldNotContain(Secret);
        return JsonSerializer.Deserialize<T>(text, JsonSerializerOptions.Web)!;
    }

    private Task<OrganizationMailbox> DescribeAsync() => AnswerAsync<OrganizationMailbox>(HttpMethod.Get, InternalRoutes.OrganizationMailbox);

    private Task<ReadMailboxResponse> ReadAsync(DateTimeOffset since, IReadOnlyList<string>? skip = null, int max = 20) =>
        AnswerAsync<ReadMailboxResponse>(HttpMethod.Post, InternalRoutes.OrganizationMessages, new ReadMailboxRequest(since, skip, max));

    [Fact]
    public async Task Whose_mailbox_it_is_and_what_can_be_done_with_it_is_said_without_a_secret()
    {
        var nothing = await DescribeAsync();
        (nothing.Address, nothing.CanSend, nothing.CanBeRead).ShouldBe((null, false, false));
        nothing.SendProblem.ShouldNotBeNull().Message.ShouldNotBeNullOrEmpty();
        nothing.ReadProblem.ShouldNotBeNull();

        await MailTestKit.SendThroughAMailServerAsync(platform);
        var server = await DescribeAsync();
        (server.Address, server.Name, server.CanSend, server.SendProblem, server.CanBeRead).ShouldBe((MailTestKit.OrganizationAddress, MailTestKit.OrganizationName, true, null, false));
        server.ReadProblem.ShouldNotBeNull().Code.ShouldBe(MailErrorCodes.CannotBeRead);

        await MailTestKit.ClearOrganizationAsync();
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        var microsoft = await DescribeAsync();
        (microsoft.Address, microsoft.CanSend, microsoft.CanBeRead, microsoft.ReadProblem).ShouldBe((MailTestKit.OrganizationAddress, true, true, null));
    }

    [Fact]
    public async Task Only_a_service_with_the_key_is_answered_and_only_on_the_internal_port()
    {
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        platform.Mailbox.Receive(new IncomingMail("sales@supplier.example", "Offer for RFQ-26-00001"));
        var read = new ReadMailboxRequest(TimeProvider.System.GetUtcNow().AddHours(-1), null, 20);
        (HttpMethod Method, string Url, object? Body)[] calls =
        [
            (HttpMethod.Get, InternalRoutes.OrganizationMailbox, null),
            (HttpMethod.Post, InternalRoutes.OrganizationMessages, read),
            (HttpMethod.Post, InternalRoutes.OrganizationAttachment, new MailboxAttachmentRequest("a", "b")),
        ];

        foreach (var (method, url, body) in calls)
        {
            using var withoutKey = await InternalAsync(method, url, body, key: null);
            withoutKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, url);
            using var wrongKey = await InternalAsync(method, url, body, key: "guessed");
            wrongKey.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, url);
            using var publicPort = await InternalAsync(method, url, body, port: "7101");
            publicPort.StatusCode.ShouldBe(HttpStatusCode.NotFound, url);
        }

        platform.Mailbox.Opened.ShouldBe(0);
    }

    [Fact]
    public async Task Of_mail_that_may_belong_to_an_RFQ_everything_is_handed_on_and_of_any_other_only_that_it_was_looked_at()
    {
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        var since = TimeProvider.System.GetUtcNow().AddMinutes(-10);
        byte[] offer = [1, 2, 3, 4];
        var reset = platform.Mailbox.Receive(new IncomingMail("postmaster@elsewhere.example", "Undeliverable: Reset your password", "Nobody of that name.") { At = since.AddMinutes(1) });
        var answer = platform.Mailbox.Receive(new IncomingMail("sales@supplier.example", "RE: our request [Ref 4711-2]", "Dear buyer") { At = since.AddMinutes(2), Files = [new MailFile("Offer.pdf", offer, "application/pdf")] });
        var byHand = platform.Mailbox.SendByHand("sales@supplier.example", "RFQ-26-00001", "Any news?");

        var read = await ReadAsync(since);

        (read.Address, read.HasMore).ShouldBe((MailTestKit.OrganizationAddress, false));
        read.LookedAt.ShouldBe([reset, answer, byHand]);
        read.Messages.Select(message => (message.MessageId, message.IsOwn)).ShouldBe([(answer, false), (byHand, true)]);
        var received = read.Messages[0];
        (received.FromName, received.FromAddress, received.Subject, received.Text, received.IsAutomatic, received.IsDeliveryFailure).ShouldBe(("Sales", "sales@supplier.example", "RE: our request [Ref 4711-2]", "Dear buyer", false, false));
        var file = received.Attachments.ShouldHaveSingleItem();
        (file.Name, file.Size, file.Kind).ShouldBe(("Offer.pdf", 4L, MailboxAttachmentKinds.File));

        // Its file, by the ids the mail service knows it by.
        using (var bytes = await InternalAsync(HttpMethod.Post, InternalRoutes.OrganizationAttachment, new MailboxAttachmentRequest(received.Id, file.Id)))
        {
            bytes.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await bytes.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(offer);
        }

        using (var gone = await InternalAsync(HttpMethod.Post, InternalRoutes.OrganizationAttachment, new MailboxAttachmentRequest(received.Id, "another")))
        {
            await gone.ProblemAsync(HttpStatusCode.NotFound, MailErrorCodes.MessageGone);
        }

        // A few at a time, from a moment on, without what was looked at before.
        var first = await ReadAsync(since, max: 1);
        (first.HasMore, first.ReadUpTo, first.Messages.Count).ShouldBe((true, since.AddMinutes(1).AddTicks(-(since.Ticks % TimeSpan.TicksPerMicrosecond)), 0));
        var rest = await ReadAsync(first.ReadUpTo!.Value, skip: [reset, answer]);
        rest.LookedAt.ShouldBe([byHand]);
    }

    [Fact]
    public async Task Of_a_mail_that_cannot_be_opened_only_which_one_and_when_is_said_and_the_others_are_handed_on()
    {
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        var since = TimeProvider.System.GetUtcNow().AddMinutes(-10);
        since = since.AddTicks(-(since.Ticks % TimeSpan.TicksPerSecond));
        var spoiled = platform.Mailbox.Spoil(platform.Mailbox.Receive(new IncomingMail("sales@supplier.example", "Offer for RFQ-26-00001") { At = since.AddMinutes(1) }));
        var answer = platform.Mailbox.Receive(new IncomingMail("sales@supplier.example", "RE: our request [Ref 4711]") { At = since.AddMinutes(2) });
        var ours = platform.Mailbox.Spoil(platform.Mailbox.SendByHand("sales@supplier.example", "RFQ-26-00001", "Any news?"));

        var read = await ReadAsync(since);

        read.LookedAt.ShouldBe([spoiled, answer, ours]);
        read.Messages.ShouldHaveSingleItem().MessageId.ShouldBe(answer);
        read.Unreadable.Select(mail => (mail.MessageId, mail.IsSent)).ShouldBe([(spoiled, false), (ours, true)]);
        (read.Unreadable[0].At, read.HasMore).ShouldBe((since.AddMinutes(1), false));
        JsonSerializer.Serialize(read.Unreadable).ShouldNotContain("supplier.example", Case.Insensitive, "it is not known whose business it is");

        // Whoever tries it again later does not have it opened meanwhile.
        var opened = platform.Mailbox.Opened;
        (await ReadAsync(since, skip: read.LookedAt)).LookedAt.ShouldBeEmpty();
        platform.Mailbox.Opened.ShouldBe(opened);
    }

    [Fact]
    public async Task A_mailbox_that_cannot_be_read_says_why_in_words_without_an_address()
    {
        await MailTestKit.SendThroughAMailServerAsync(platform);
        using (var refused = await InternalAsync(HttpMethod.Post, InternalRoutes.OrganizationMessages, new ReadMailboxRequest(TimeProvider.System.GetUtcNow(), null, 20)))
        {
            (await refused.ReadJsonAsync()).Text("code").ShouldBe(MailErrorCodes.CannotBeRead);
        }

        await MailTestKit.ClearOrganizationAsync();
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        platform.Mailbox.Refuse("Access is denied to boss@example.test today.");
        using var failed = await InternalAsync(HttpMethod.Post, InternalRoutes.OrganizationMessages, new ReadMailboxRequest(TimeProvider.System.GetUtcNow(), null, 20));
        var problem = await failed.ReadJsonAsync();
        problem.Text("code").ShouldBe(MailErrorCodes.ReadFailed);
        problem.ToString().ShouldContain("Access is denied to (address) today.");
        problem.ToString().ShouldNotContain("boss@example.test");
    }

    [Fact]
    public async Task What_is_sent_as_the_organization_leaves_from_its_address_whoever_asks_and_once_for_a_request()
    {
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        var person = await Visitor.SignInAsync(platform);
        var body = new
        {
            senderUserId = person.User.Id,
            requestId = $"test-{Guid.NewGuid():N}",
            to = "buyer@supplier-office.example.test",
            subject = "Request for quotation RFQ-26-00001",
            body = "Please quote.",
            asOrganization = true,
        };

        var sent = await AnswerAsync<JsonElement>(HttpMethod.Post, InternalRoutes.MailSend, body);
        var again = await AnswerAsync<JsonElement>(HttpMethod.Post, InternalRoutes.MailSend, body);

        (sent.Text("outcome"), again.Text("outcome")).ShouldBe((MailOutcomes.Sent, MailOutcomes.AlreadySent));
        var mail = platform.Delivery.All.ShouldHaveSingleItem();
        (mail.Route.SenderAddress, mail.Route.SenderName, mail.Message.To).ShouldBe((MailTestKit.OrganizationAddress, MailTestKit.OrganizationName, "buyer@supplier-office.example.test"));
    }

    /// <summary>The service that asked is restarted, say, just as the mail goes. Breaking off then would leave nobody knowing whether it went.</summary>
    [Fact]
    public async Task A_mail_that_has_begun_to_go_is_sent_and_remembered_though_whoever_asked_has_gone()
    {
        await MailTestKit.SendThroughMicrosoft365Async(platform);
        var person = await Visitor.SignInAsync(platform);
        var body = new
        {
            senderUserId = person.User.Id,
            requestId = $"test-{Guid.NewGuid():N}",
            to = "buyer@supplier-office.example.test",
            subject = "Request for quotation RFQ-26-00001",
            body = "Please quote.",
            asOrganization = true,
        };

        platform.Delivery.TakeTime(TimeSpan.FromMilliseconds(400));
        using (var leaving = CancellationTokenSource.CreateLinkedTokenSource(Ct))
        {
            var asking = InternalAsync(HttpMethod.Post, InternalRoutes.MailSend, body, until: leaving.Token);
            await Soon.TrueAsync(() => platform.Delivery.Begun == 1, "the mail service was never asked");
            await leaving.CancelAsync();
            await Should.ThrowAsync<OperationCanceledException>(() => asking);
        }

        await Soon.TrueAsync(() => platform.Delivery.All.Count == 1, "the mail did not go");
        JsonElement again = default;
        await Soon.TrueAsync(
            async () =>
            {
                using var response = await InternalAsync(HttpMethod.Post, InternalRoutes.MailSend, body);
                again = await response.ReadJsonAsync();
                return response.IsSuccessStatusCode;
            },
            "what came of it was not remembered");
        again.Text("outcome").ShouldBe(MailOutcomes.AlreadySent);
        platform.Delivery.All.Count.ShouldBe(1);
    }
}
