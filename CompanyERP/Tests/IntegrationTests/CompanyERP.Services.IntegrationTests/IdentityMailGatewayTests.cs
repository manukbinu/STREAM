using System.Net.Http.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Infrastructure;
using CompanyERP.Contracts.Mail;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// What the Administration service makes of what Identity answers when it is asked to send a mail (docs/adr/0066). The difference that counts is whether the mail can have gone: only one that cannot is a
/// failure, whose words may be changed and which may be sent anew.
/// </summary>
public sealed class IdentityMailGatewayTests
{
    private static readonly OutgoingMail Mail = new(7, "rfq-enquiry-1", "sales@supplier.example", [], "Request for quotation RFQ-26-00012 [Ref 1]", "Please quote.", [new OutgoingAttachment("a.pdf", "application/pdf", [1, 2, 3])]);

    /// <summary>Identity, answering in this way.</summary>
    private sealed class Identity(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("http://identity.test"), Timeout = TimeSpan.FromSeconds(5) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request, cancellationToken);
    }

    private static IdentityMailGateway Answering(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) => new(new Identity(answer));

    private static IdentityMailGateway Answering(HttpStatusCode status, object? body = null) =>
        Answering((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = body is null ? null : JsonContent.Create(body) }));

    [Fact]
    public async Task It_asks_for_the_mail_to_go_from_the_organizations_mailbox_in_the_name_of_the_person()
    {
        SendMailRequest? asked = null;
        var gateway = Answering(async (request, cancellationToken) =>
        {
            request.RequestUri!.AbsolutePath.ShouldBe("/internal/v1/mail/send");
            asked = await request.Content!.ReadFromJsonAsync<SendMailRequest>(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new SendMailResponse(MailOutcomes.Sent)) };
        });

        (await gateway.SendAsync(Mail, Ct)).IsSuccess.ShouldBeTrue();

        (asked!.AsOrganization, asked.SenderUserId, asked.RequestId, asked.To, asked.Subject).ShouldBe((true, 7, "rfq-enquiry-1", "sales@supplier.example", Mail.Subject));
        asked.Attachments.ShouldHaveSingleItem().ContentBase64.ShouldBe(Convert.ToBase64String([1, 2, 3]));
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, "mail.delivery_failed", false)]
    [InlineData(HttpStatusCode.UnprocessableEntity, "mail.not_configured", false)]
    [InlineData(HttpStatusCode.Conflict, "mail.in_progress", true)]
    public async Task What_Identity_says_is_told_in_its_words_without_an_address(HttpStatusCode status, string code, bool mayHaveGone)
    {
        var sent = await Answering(status, new { code, detail = "550 <sales@supplier.example> user unknown" }).SendAsync(Mail, Ct);

        (sent.Error!.Code, sent.Error.Message, sent.Error.MayHaveGone()).ShouldBe((code, "550 (address) user unknown", mayHaveGone));
    }

    /// <summary>A fault of the server is no answer: the mail may have gone just before it.</summary>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task After_a_fault_of_the_server_it_is_not_known_whether_the_mail_has_gone(HttpStatusCode status)
    {
        var sent = await Answering(status, new { code = "server.unexpected", detail = "Something went wrong." }).SendAsync(Mail, Ct);

        (sent.Error!.Code, sent.Error.MayHaveGone()).ShouldBe(("mail.no_answer", true));
        sent.Error.Message.ShouldBe("It is not known whether the email has gone: the answer of the mail service did not come. Try again in a few minutes. It is not sent twice.");
    }

    [Theory]
    [InlineData(HttpRequestError.ConnectionError, "mail.delivery_failed", false)]
    [InlineData(HttpRequestError.NameResolutionError, "mail.delivery_failed", false)]
    [InlineData(HttpRequestError.SecureConnectionError, "mail.delivery_failed", false)]
    [InlineData(HttpRequestError.ResponseEnded, "mail.no_answer", true)]
    [InlineData(HttpRequestError.Unknown, "mail.no_answer", true)]
    public async Task Without_a_connection_nothing_has_gone_and_when_it_broke_off_nobody_knows(HttpRequestError error, string code, bool mayHaveGone)
    {
        var sent = await Answering((_, _) => throw new HttpRequestException(error, "no")).SendAsync(Mail, Ct);

        (sent.Error!.Code, sent.Error.MayHaveGone()).ShouldBe((code, mayHaveGone));
    }

    [Fact]
    public async Task An_answer_that_does_not_come_in_time_is_none()
    {
        var sent = await Answering((_, _) => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 60 seconds elapsing.", new TimeoutException())).SendAsync(Mail, Ct);

        sent.Error!.Code.ShouldBe("mail.no_answer");
    }

    [Theory]
    [InlineData("<html>Not found</html>", "text/html")]
    [InlineData("", "application/json")]
    [InlineData("[]", "application/json")]
    [InlineData("""{"code":7,"detail":null}""", "application/json")]
    public async Task Words_that_nobody_can_read_are_a_refusal_without_a_reason(string body, string type)
    {
        var sent = await Answering((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent(body, System.Text.Encoding.UTF8, type) })).SendAsync(Mail, Ct);

        (sent.Error!.Code, sent.Error.Message).ShouldBe(("mail.delivery_failed", "The email could not be sent."));
    }

    [Fact]
    public async Task Whoever_stops_it_is_not_told_anything_of_the_mail()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var gateway = Answering(async (_, cancellationToken) =>
        {
            await stop.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await Should.ThrowAsync<OperationCanceledException>(() => gateway.SendAsync(Mail, stop.Token));
    }
}
