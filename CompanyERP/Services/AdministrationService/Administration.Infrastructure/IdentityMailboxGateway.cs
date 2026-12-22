using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Mail;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.Administration.Infrastructure;

/// <summary>Asks Identity's internal port about the organization's mailbox (docs/adr/0066). Identity signs in to it; nothing that signs in ever comes here.</summary>
internal sealed class IdentityMailboxGateway(IHttpClientFactory httpClients) : IMailboxGateway
{
    // The client's own limit is meant for quick questions. Identity opens up to twenty mails before it answers. It begins no further one after half a minute or so, and may wait up to a minute for the last.
    private static readonly TimeSpan ReadingTakes = TimeSpan.FromSeconds(100);
    private static readonly TimeSpan FileTakes = TimeSpan.FromSeconds(60);

    private static readonly Error NoAnswer = Error.BusinessRule("mail.unavailable", "The mail service did not answer. Try again in a moment.");

    public Task<Result<OrganizationMailbox>> DescribeAsync(CancellationToken cancellationToken) =>
        AskAsync(
            limit: null,
            client => client.GetAsync(new Uri(InternalRoutes.OrganizationMailbox, UriKind.Relative), cancellationToken),
            content => content.ReadFromJsonAsync<OrganizationMailbox>(cancellationToken),
            cancellationToken);

    public Task<Result<ReadMailboxResponse>> ReadAsync(ReadMailboxRequest request, CancellationToken cancellationToken) =>
        AskAsync(
            ReadingTakes,
            client => client.PostAsJsonAsync(new Uri(InternalRoutes.OrganizationMessages, UriKind.Relative), request, cancellationToken),
            content => content.ReadFromJsonAsync<ReadMailboxResponse>(cancellationToken),
            cancellationToken);

    public Task<Result<byte[]>> ReadAttachmentAsync(string messageId, string attachmentId, CancellationToken cancellationToken) =>
        AskAsync(
            FileTakes,
            client => client.PostAsJsonAsync(new Uri(InternalRoutes.OrganizationAttachment, UriKind.Relative), new MailboxAttachmentRequest(messageId, attachmentId), cancellationToken),
            async content => (byte[]?)await content.ReadAsByteArrayAsync(cancellationToken),
            cancellationToken);

    private async Task<Result<T>> AskAsync<T>(TimeSpan? limit, Func<HttpClient, Task<HttpResponseMessage>> ask, Func<HttpContent, Task<T?>> read, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            using var client = httpClients.CreateClient(InternalClients.Identity);
            client.Timeout = limit ?? client.Timeout;
            using var response = await ask(client);
            if (!response.IsSuccessStatusCode)
            {
                return await IdentityMailAnswers.FailureAsync(response, NoAnswer.Message, cancellationToken);
            }

            return await read(response.Content) is { } answer ? Result.Success(answer) : NoAnswer;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
        {
            return NoAnswer;
        }
    }
}
