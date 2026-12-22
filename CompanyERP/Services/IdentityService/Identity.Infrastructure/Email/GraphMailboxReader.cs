using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CompanyERP.Contracts.Mail;
using CompanyERP.Identity.Application.Abstractions;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>
/// Reads a Microsoft 365 mailbox through Microsoft Graph, with the application's own sign-in (it needs the application permission Mail.Read). It only ever asks: no mail is marked as read, moved or
/// deleted. The mails are listed by when they were received; each is then opened on its own, because only then is its text given as plain text and its head with it.
/// </summary>
internal sealed class GraphMailboxReader(IHttpClientFactory clients) : IMailboxReader
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public async Task<IMailboxSession> OpenAsync(MailRoute route, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(route);

        var http = clients.CreateClient(MicrosoftGraph.HttpClientName);
        var (token, refusal) = await PatientlyAsync(limit => MicrosoftGraph.SignInAsync(http, route, limit), cancellationToken);
        return refusal is null ? new Session(http, route.SenderAddress, token ?? string.Empty) : throw new MailboxReadException(refusal);
    }

    /// <summary>Asks something of Microsoft, for a limited time, and says in one way what went wrong.</summary>
    private static async Task<T> PatientlyAsync<T>(Func<CancellationToken, Task<T>> ask, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Patience);

        try
        {
            return await ask(limit.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MailboxReadException("Microsoft 365 did not answer in time.", exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw new MailboxReadException("Microsoft 365 could not be reached.", exception)
            {
                IsGeneral = exception is HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError },
            };
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new MailboxReadException("Microsoft 365 gave an answer that cannot be read.", exception);
        }
    }

    private sealed class Session(HttpClient http, string mailbox, string token) : IMailboxSession
    {
        private const int PageSize = 100;

        // A page holds a hundred mails, and the one who asks can name five thousand that are to be passed over.
        private const int MaxPages = 60;

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private string? _sentItems;

        public async Task<MailboxListing> ListAsync(DateTimeOffset since, Func<string, bool> skip, int max, CancellationToken cancellationToken)
        {
            _sentItems ??= (await GetAsync<Folder>(MicrosoftGraph.Of(mailbox, "mailFolders/sentitems?$select=id"), mayBeGone: true, cancellationToken))?.Id ?? string.Empty;

            // The list of all mails leaves the junk folder out, and a reply from an address the mailbox has not met is easily taken for junk.
            var (all, moreOfAll) = await ListFolderAsync("messages", since, skip, max, isJunk: false, cancellationToken);
            var (junk, moreOfJunk) = await ListFolderAsync("mailFolders/junkemail/messages", since, skip, max, isJunk: true, cancellationToken);

            // A list that goes on says nothing about what comes after its last mail, so nothing later than that is taken from the other one either: whoever asks goes on from the last mail they were given.
            var upTo = DateTimeOffset.MaxValue;
            foreach (var (entries, goesOn) in new[] { (all, moreOfAll), (junk, moreOfJunk) })
            {
                if (goesOn && (entries.Count == 0 ? DateTimeOffset.MinValue : entries[^1].At) is var end && end < upTo)
                {
                    upTo = end;
                }
            }

            // A mail can lie here twice: as it was sent, and as it came back because the mailbox was among those it went to. The one that was sent is the one that counts.
            var once = all.Concat(junk)
                .Where(entry => entry.At <= upTo)
                .GroupBy(entry => entry.MessageId, StringComparer.Ordinal)
                .Select(same => same.OrderByDescending(entry => entry.IsSent).ThenByDescending(entry => entry.IsJunk).ThenBy(entry => entry.At).First())
                .OrderBy(entry => entry.At)
                .ToList();
            return new MailboxListing([.. once.Take(max)], moreOfAll || moreOfJunk || once.Count > max);
        }

        public async Task<MailboxItem?> ReadAsync(MailboxEntry entry, CancellationToken cancellationToken)
        {
            var path = $"messages/{Uri.EscapeDataString(entry.Id)}";
            var mail = await GetAsync<Message>(
                MicrosoftGraph.Of(mailbox, $"{path}?$select=subject,from,sender,toRecipients,ccRecipients,bccRecipients,body,internetMessageHeaders"),
                mayBeGone: true,
                cancellationToken);
            if (mail is null)
            {
                return null;
            }

            // Asked for every mail: the mail service says "no files" of one whose files are all marked as shown within the text, and some mail programs mark every file so.
            var files = await AttachmentsAsync(MicrosoftGraph.Of(mailbox, $"{path}/attachments?$select=id,name,contentType,size,isInline"), cancellationToken);

            var from = mail.From?.EmailAddress ?? mail.Sender?.EmailAddress;
            var text = mail.Body?.Content ?? string.Empty;
            return new MailboxItem(
                entry,
                Clean(from?.Name),
                Clean(from?.Value),
                [.. new[] { mail.ToRecipients, mail.CcRecipients, mail.BccRecipients }.SelectMany(some => some ?? []).Select(one => Clean(one.EmailAddress?.Value)).OfType<string>()],
                mail.Subject ?? string.Empty,
                text.Length <= MailboxLimits.MaxText ? text : text[..MailboxLimits.MaxText],
                text.Length > MailboxLimits.MaxText,
                [.. (mail.InternetMessageHeaders ?? []).Where(header => header.Name is not null).Select(header => new MailHeader(header.Name!, header.Value ?? string.Empty))],
                [.. files.Where(file => file.Id is not null).Select(file => new MailboxItemAttachment(file.Id!, Clean(file.Name) ?? "attachment", Clean(file.ContentType), file.Size ?? 0, file.IsInline ?? false, KindOf(file.Type)))]);
        }

        /// <summary>What hangs on a mail, page by page if it is given so, up to as many as are told of. All of the pages together take no longer than one answer may.</summary>
        private Task<List<Attachment>> AttachmentsAsync(Uri address, CancellationToken cancellationToken) =>
            PatientlyAsync(
                async patience =>
                {
                    var found = new List<Attachment>();
                    for (var next = address; next is not null && found.Count < MailboxLimits.MaxAttachments;)
                    {
                        var page = await AskAsync<Listed<Attachment>>(next, mayBeGone: true, patience);
                        found.AddRange(page?.Value ?? []);
                        next = page?.NextLink is { } link && page.Value is { Count: > 0 } ? NextPage(link) : null;
                    }

                    return found;
                },
                cancellationToken);

        public Task<byte[]?> ReadAttachmentAsync(string messageId, string attachmentId, int limit, CancellationToken cancellationToken) =>
            PatientlyAsync(
                async patience =>
                {
                    using var request = Asking(MicrosoftGraph.Of(mailbox, $"messages/{Uri.EscapeDataString(messageId)}/attachments/{Uri.EscapeDataString(attachmentId)}/$value"));
                    using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, patience);

                    // Not found: it has gone. Not allowed: it is a link to a file that is kept elsewhere, and has no bytes here.
                    if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
                    {
                        return null;
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        throw await RefusedAsync(response, patience);
                    }

                    return await UpToAsync(response, limit, patience);
                },
                cancellationToken);

        private async Task<(List<MailboxEntry> Entries, bool HasMore)> ListFolderAsync(string folder, DateTimeOffset since, Func<string, bool> skip, int max, bool isJunk, CancellationToken cancellationToken)
        {
            var from = since.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            var next = MicrosoftGraph.Of(
                mailbox,
                $"{folder}?$filter=receivedDateTime%20ge%20{from}&$orderby=receivedDateTime%20asc&$top={PageSize}&$select=id,internetMessageId,receivedDateTime,parentFolderId,isDraft");

            var entries = new List<MailboxEntry>();
            for (var page = 0; page < MaxPages; page++)
            {
                var listed = await GetAsync<Listed<Entry>>(next, mayBeGone: false, cancellationToken) ?? new Listed<Entry>(null, null);
                foreach (var found in listed.Value ?? [])
                {
                    // Nobody has sent a draft yet.
                    if (found is not { Id: { } id, ReceivedDateTime: { } at } || found.IsDraft == true)
                    {
                        continue;
                    }

                    var messageId = Clean(found.InternetMessageId) ?? id;
                    if (skip(messageId))
                    {
                        continue;
                    }

                    if (entries.Count == max)
                    {
                        return (entries, true);
                    }

                    entries.Add(new MailboxEntry(id, messageId, at.ToUniversalTime(), IsSent: found.ParentFolderId is { } parent && parent == _sentItems, isJunk));
                }

                if (listed.NextLink is null)
                {
                    return (entries, false);
                }

                next = NextPage(listed.NextLink);
            }

            return (entries, true);
        }

        /// <summary>The address of the next page is Microsoft's own; the token goes nowhere else, whatever an answer says.</summary>
        private static Uri NextPage(string link) =>
            link.StartsWith(MicrosoftGraph.Root, StringComparison.Ordinal) ? new Uri(link) : throw new MailboxReadException("Microsoft 365 gave an answer that cannot be read.");

        private Task<T?> GetAsync<T>(Uri address, bool mayBeGone, CancellationToken cancellationToken)
            where T : class =>
            PatientlyAsync(patience => AskAsync<T>(address, mayBeGone, patience), cancellationToken);

        private async Task<T?> AskAsync<T>(Uri address, bool mayBeGone, CancellationToken cancellationToken)
            where T : class
        {
            using var request = Asking(address);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (mayBeGone && response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw await RefusedAsync(response, cancellationToken);
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
        }

        /// <summary>The text of a mail as plain text, and ids that stay the same when somebody moves the mail to another folder.</summary>
        private HttpRequestMessage Asking(Uri address)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.TryAddWithoutValidation("Prefer", ["outlook.body-content-type=\"text\"", "IdType=\"ImmutableId\""]);
            return request;
        }

        private static async Task<MailboxReadException> RefusedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            var reason = await MicrosoftGraph.ReasonAsync(response, cancellationToken);
            return new MailboxReadException(response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                    $"Microsoft 365 did not let the mailbox be read. Check that the app registration has the application permission Mail.Read with admin consent, and that it covers this mailbox. {reason}",
                HttpStatusCode.NotFound => $"Microsoft 365 does not know the mailbox. Check the sender address. {reason}",
                HttpStatusCode.TooManyRequests => $"Microsoft 365 asks to be left alone for a moment. {reason}",
                _ => $"Microsoft 365 could not answer. {reason}",
            })
            {
                IsGeneral = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests,
            };
        }

        /// <summary>The whole answer, or nothing when it is longer than it may be.</summary>
        private static async Task<byte[]?> UpToAsync(HttpResponseMessage response, int limit, CancellationToken cancellationToken)
        {
            if (response.Content.Headers.ContentLength > limit)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var content = new MemoryStream();
            var buffer = new byte[81_920];
            while (await stream.ReadAsync(buffer, cancellationToken) is var read and > 0)
            {
                if (content.Length + read > limit)
                {
                    return null;
                }

                content.Write(buffer, 0, read);
            }

            return content.ToArray();
        }

        private static string KindOf(string? type) => type switch
        {
            "#microsoft.graph.itemAttachment" => MailboxAttachmentKinds.Mail,
            "#microsoft.graph.referenceAttachment" => MailboxAttachmentKinds.Link,
            _ => MailboxAttachmentKinds.File,
        };

        private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    // Microsoft's own shapes, as far as they are read.

    private sealed record Folder(string? Id);

    private sealed record Listed<T>(IReadOnlyList<T>? Value, [property: JsonPropertyName("@odata.nextLink")] string? NextLink);

    private sealed record Entry(string? Id, string? InternetMessageId, DateTimeOffset? ReceivedDateTime, string? ParentFolderId, bool? IsDraft);

    private sealed record Message(
        string? Subject,
        Recipient? From,
        Recipient? Sender,
        IReadOnlyList<Recipient>? ToRecipients,
        IReadOnlyList<Recipient>? CcRecipients,
        IReadOnlyList<Recipient>? BccRecipients,
        Body? Body,
        IReadOnlyList<Header>? InternetMessageHeaders);

    private sealed record Recipient(Address? EmailAddress);

    private sealed record Address(string? Name, [property: JsonPropertyName("address")] string? Value);

    private sealed record Body(string? Content);

    private sealed record Header(string? Name, string? Value);

    private sealed record Attachment([property: JsonPropertyName("@odata.type")] string? Type, string? Id, string? Name, string? ContentType, long? Size, bool? IsInline);
}
