using System.Net;
using System.Text.Json;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Mail;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.Identity.Infrastructure.Email;

namespace CompanyERP.Identity.Tests.Mail;

/// <summary>Sending through Microsoft 365, against answers written here: the sign-in it shares with the reading of the mailbox, what is handed over, and what is said when Microsoft says no.</summary>
public sealed class GraphMailDeliveryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static MailRoute Route { get; } = new(
        MailMethods.Microsoft365,
        "office@company.example",
        "The company",
        Host: null,
        Port: 0,
        UseTls: false,
        Username: null,
        Password: null,
        TenantId: "the-tenant",
        ClientId: "the-application",
        ClientSecret: "the-secret-of-the-tests",
        KeepCopy: true);

    private static readonly EmailMessage Mail = new("sales@supplier.example", "Enquiry [Ref 10482]", "Please quote.")
    {
        Cc = ["copy@supplier.example"],
        Attachments = [new EmailAttachment("Enquiry.pdf", "application/pdf", [1, 2, 3])],
    };

    private sealed class Policy : IOwnMailServerPolicy
    {
        public IReadOnlyList<int> Ports => OwnMailServerRules.DefaultPorts;

        public bool AllowLocal => false;
    }

    private static MailDelivery Delivery(MicrosoftGraphStub microsoft) => new(microsoft, TimeProvider.System, new OwnMailServerGuard(new Policy()));

    [Fact]
    public async Task A_mail_is_handed_over_as_the_mailbox_and_filed_among_what_it_sent()
    {
        var microsoft = new MicrosoftGraphStub().On("/sendMail", string.Empty, HttpStatusCode.Accepted).Otherwise();

        await Delivery(microsoft).DeliverAsync(Route, Mail, Ct);

        microsoft.Requests.Count.ShouldBe(2);
        var sent = microsoft.Requests[1];
        (sent.Method, sent.Path, sent.Authorization).ShouldBe((HttpMethod.Post, "/v1.0/users/office@company.example/sendMail", $"Bearer {MicrosoftGraphStub.Token}"));

        using var body = JsonDocument.Parse(sent.Body!);
        body.RootElement.GetProperty("saveToSentItems").GetBoolean().ShouldBeTrue();
        var message = body.RootElement.GetProperty("message");
        message.GetProperty("subject").GetString().ShouldBe("Enquiry [Ref 10482]");
        message.GetProperty("toRecipients")[0].GetProperty("emailAddress").GetProperty("address").GetString().ShouldBe("sales@supplier.example");
        message.GetProperty("ccRecipients")[0].GetProperty("emailAddress").GetProperty("address").GetString().ShouldBe("copy@supplier.example");
        message.GetProperty("attachments")[0].GetProperty("contentBytes").GetString().ShouldBe(Convert.ToBase64String([1, 2, 3]));
    }

    [Fact]
    public async Task A_refused_sign_in_and_a_refused_mail_say_what_to_look_at()
    {
        var signIn = new MicrosoftGraphStub().On("/oauth2/v2.0/token", """{ "error": "invalid_client", "error_description": "AADSTS7000215: Invalid client secret provided." }""", HttpStatusCode.Unauthorized);
        var refused = await Should.ThrowAsync<MailDeliveryException>(() => Delivery(signIn).DeliverAsync(Route, Mail, Ct));
        refused.Message.ShouldBe("Microsoft refused the sign-in. Check the tenant ID, client ID and client secret. (401) AADSTS7000215: Invalid client secret provided.");
        signIn.OfMailbox.ShouldBeEmpty();

        var sending = new MicrosoftGraphStub().On("/sendMail", """{ "error": { "code": "ErrorAccessDenied", "message": "Access is denied. Check credentials and try again." } }""", HttpStatusCode.Forbidden).Otherwise();
        (await Should.ThrowAsync<MailDeliveryException>(() => Delivery(sending).DeliverAsync(Route, Mail, Ct)))
            .Message.ShouldBe("Microsoft 365 did not accept the email. Check the sender address and the Mail.Send permission. (403) Access is denied. Check credentials and try again.");
    }
}
