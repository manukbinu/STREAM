using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Mail;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>Sends by SMTP, or through Microsoft Graph for Microsoft 365 (an application sign-in, no mailbox password).</summary>
internal sealed class MailDelivery(IHttpClientFactory clients, TimeProvider time, OwnMailServerGuard ownServers) : IMailDelivery
{
    public const string HttpClientName = "microsoft-graph";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public async Task DeliverAsync(MailRoute route, EmailMessage message, CancellationToken cancellationToken)
    {
        if (route.Method == MailRoute.PickupMethod)
        {
            await WriteToPickupAsync(route, message, cancellationToken);
            return;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Patience);

        try
        {
            // A mail server the person named is looked at before it is connected to (docs/adr/0054); the organization's is its own business.
            if (route.ChosenByPerson)
            {
                await ownServers.EnsureAsync(route.Host, route.Port, limit.Token);
            }

            if (route.Method == MailMethods.Microsoft365)
            {
                await SendByGraphAsync(route, message, limit.Token);
            }
            else
            {
                await SendBySmtpAsync(route, message, limit.Token);
            }
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MailDeliveryException("The mail service did not answer in time.", exception);
        }
        catch (SmtpException exception)
        {
            throw new MailDeliveryException(exception.InnerException is { } inner ? $"{exception.Message} {inner.Message}" : exception.Message, exception);
        }
        catch (HttpRequestException exception)
        {
            throw new MailDeliveryException("Microsoft 365 could not be reached.", exception);
        }
        catch (FormatException exception)
        {
            throw new MailDeliveryException("The sender or recipient address is not valid.", exception);
        }
    }

    private async Task WriteToPickupAsync(MailRoute route, EmailMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await PickupMailbox.WriteAsync(route.Host ?? string.Empty, time, route.SenderAddress, route.SenderName, message, cancellationToken);
        }
        catch (IOException exception)
        {
            throw new MailDeliveryException("The message could not be written to the pickup folder.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new MailDeliveryException("The message could not be written to the pickup folder.", exception);
        }
    }

    private static async Task SendBySmtpAsync(MailRoute route, EmailMessage message, CancellationToken cancellationToken)
    {
        using var mail = new MailMessage
        {
            From = new MailAddress(route.SenderAddress, route.SenderName),
            Subject = message.Subject,
            Body = message.Body,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };
        mail.To.Add(new MailAddress(message.To));
        foreach (var copy in message.Cc)
        {
            mail.CC.Add(new MailAddress(copy));
        }

        // SMTP files nothing in the sender's Sent Items, so the person who sent it is sent a copy.
        if (route.KeepCopy)
        {
            mail.Bcc.Add(new MailAddress(route.SenderAddress));
        }

        foreach (var file in message.Attachments)
        {
            mail.Attachments.Add(new Attachment(new MemoryStream(file.Content, writable: false), file.FileName, file.ContentType));
        }

        using var client = new SmtpClient(route.Host, route.Port) { EnableSsl = route.UseTls };
        if (!string.IsNullOrWhiteSpace(route.Username))
        {
            client.Credentials = new NetworkCredential(route.Username, route.Password);
        }

        await client.SendMailAsync(mail, cancellationToken);
    }

    private async Task SendByGraphAsync(MailRoute route, EmailMessage message, CancellationToken cancellationToken)
    {
        using var http = clients.CreateClient(HttpClientName);

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = route.ClientId ?? string.Empty,
            ["client_secret"] = route.ClientSecret ?? string.Empty,
            ["scope"] = "https://graph.microsoft.com/.default",
        });
        using var signIn = await http.PostAsync(
            new Uri($"https://login.microsoftonline.com/{Uri.EscapeDataString(route.TenantId ?? string.Empty)}/oauth2/v2.0/token"),
            form,
            cancellationToken);
        if (!signIn.IsSuccessStatusCode)
        {
            throw new MailDeliveryException($"Microsoft refused the sign-in. Check the tenant ID, client ID and client secret. {await ReasonAsync(signIn, cancellationToken)}");
        }

        var token = (await signIn.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("access_token").GetString();

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(route.SenderAddress)}/sendMail"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new Dictionary<string, object>
        {
            ["message"] = new Dictionary<string, object>
            {
                ["subject"] = message.Subject,
                ["body"] = new { contentType = "Text", content = message.Body },
                ["toRecipients"] = new[] { new { emailAddress = new { address = message.To } } },
                ["ccRecipients"] = message.Cc.Select(address => new { emailAddress = new { address } }).ToArray(),
                ["attachments"] = message.Attachments.Select(file => new Dictionary<string, object>
                {
                    ["@odata.type"] = "#microsoft.graph.fileAttachment",
                    ["name"] = file.FileName,
                    ["contentType"] = file.ContentType,
                    ["contentBytes"] = Convert.ToBase64String(file.Content),
                }).ToArray(),
            },

            // What a person sends as themselves is filed in their Sent Items; what the system sends is not.
            ["saveToSentItems"] = route.KeepCopy,
        });

        using var sent = await http.SendAsync(request, cancellationToken);
        if (!sent.IsSuccessStatusCode)
        {
            throw new MailDeliveryException($"Microsoft 365 did not accept the email. Check the sender address and the Mail.Send permission. {await ReasonAsync(sent, cancellationToken)}");
        }
    }

    /// <summary>Microsoft's own words, shortened. Neither answer repeats the secret that was sent.</summary>
    private static async Task<string> ReasonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.TryGetProperty("error_description", out var description))
            {
                text = description.GetString() ?? string.Empty;
            }
            else if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var detail))
            {
                text = detail.GetString() ?? string.Empty;
            }
        }
        catch (JsonException)
        {
            // Not JSON: say the status only.
            text = string.Empty;
        }

        var line = text.Split('\n')[0].Trim();
        return $"({(int)response.StatusCode}) {(line.Length > 300 ? line[..300] : line)}";
    }
}
