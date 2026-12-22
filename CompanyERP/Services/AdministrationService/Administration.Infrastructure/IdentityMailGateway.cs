using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Infrastructure;

/// <summary>
/// Asks Identity's internal port to send an email from the organization's mailbox, in the name of the person who sends it (<see cref="InternalRoutes.MailSend"/>), over the HTTP client every service uses to
/// ask Identity things. The answer is a success if the mail has gone (now or earlier: the request id keeps it from going twice) and otherwise Identity's own words, with every email address taken out again.
/// When Identity was asked and nothing certain came back, that is said as what it is (<see cref="MailErrorCodes.NoAnswer"/>), never as a mail that did not go.
/// </summary>
internal sealed class IdentityMailGateway(IHttpClientFactory httpClients) : IMailGateway
{
    // The client's own limit is meant for quick questions. A mail with two files can take the mail service longer than that: Identity gives it half of this, and then says so itself.
    private static readonly TimeSpan SendingTakes = TimeSpan.FromSeconds(60);

    private static readonly Error NotReached =
        Error.BusinessRule(MailErrorCodes.DeliveryFailed, "The email could not be sent right now because the mail service could not be reached. Try again in a moment.");

    private static readonly Error NoAnswer =
        Error.BusinessRule(MailErrorCodes.NoAnswer, "It is not known whether the email has gone: the answer of the mail service did not come. Try again in a few minutes. It is not sent twice.");

    public async Task<Result<Unit>> SendAsync(OutgoingMail mail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mail);

        var request = new SendMailRequest(
            mail.SenderUserId,
            mail.RequestId,
            mail.To,
            mail.Cc,
            mail.Subject,
            mail.Body,
            [.. mail.Attachments.Select(file => new MailAttachmentPayload(file.FileName, file.ContentType, Convert.ToBase64String(file.Content)))],
            AsOrganization: true);

        try
        {
            using var client = httpClients.CreateClient(InternalClients.Identity);
            client.Timeout = SendingTakes;
            using var response = await client.PostAsJsonAsync(new Uri(InternalRoutes.MailSend, UriKind.Relative), request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return Unit.Value;
            }

            // What Identity will not do, or could not, it says with a code of its own. A fault of the server is no such answer: how far the mail had come is not known.
            return response.StatusCode >= HttpStatusCode.InternalServerError ? NoAnswer : await IdentityMailAnswers.FailureAsync(response, "The email could not be sent.", cancellationToken);
        }
        catch (HttpRequestException exception) when (WasNeverAsked(exception))
        {
            return NotReached;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
        {
            return NoAnswer;
        }
    }

    /// <summary>There was no connection to ask over, so nothing can have been sent. Whatever goes wrong later can have gone wrong after the mail was handed on.</summary>
    private static bool WasNeverAsked(HttpRequestException exception) =>
        exception.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError;
}
