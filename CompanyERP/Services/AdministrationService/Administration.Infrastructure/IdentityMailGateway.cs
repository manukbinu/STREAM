using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Infrastructure;

/// <summary>
/// Asks Identity's internal port to send an email as a person, with the mail account that person set up there (<see cref="InternalRoutes.MailSend"/>), over the HTTP client every service uses to ask
/// Identity things. The answer is a success if the mail has gone (now or earlier: the request id keeps it from going twice) and otherwise Identity's own words, with every email address taken out again.
/// </summary>
internal sealed class IdentityMailGateway(IHttpClientFactory httpClients) : IMailGateway
{
    private static readonly Error Unavailable = Error.BusinessRule(
        MailErrorCodes.DeliveryFailed,
        "The email could not be sent right now because the mail service did not answer. Try again in a moment.");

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
            [.. mail.Attachments.Select(file => new MailAttachmentPayload(file.FileName, file.ContentType, Convert.ToBase64String(file.Content)))]);

        try
        {
            using var client = httpClients.CreateClient(InternalClients.Identity);
            using var response = await client.PostAsJsonAsync(new Uri(InternalRoutes.MailSend, UriKind.Relative), request, cancellationToken);
            return response.IsSuccessStatusCode ? Unit.Value : await FailureAsync(response, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
        {
            return Unavailable;
        }
    }

    private static async Task<Error> FailureAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            var code = body.TryGetProperty("code", out var found) && found.GetString() is { Length: > 0 } text ? text : MailErrorCodes.DeliveryFailed;
            var words = body.TryGetProperty("detail", out var detail) && detail.GetString() is { Length: > 0 } said ? said : "The email could not be sent.";
            return Error.BusinessRule(code, WithoutAddresses(words));
        }
        catch (JsonException)
        {
            return Unavailable;
        }
    }

    private static string WithoutAddresses(string text) =>
        Regex.Replace(text, @"<?[^\s<>""']+@[^\s<>""']+>?", "(address)", RegexOptions.None, TimeSpan.FromSeconds(1));
}
