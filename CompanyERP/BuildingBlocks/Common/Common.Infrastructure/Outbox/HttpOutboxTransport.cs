using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Activity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Infrastructure.Outbox;

/// <summary>
/// Posts a batch to the destination's internal endpoint as <c>{ "events": [ ... ] }</c> and reads one verdict per event.
/// Only a clear "this event is invalid" is a rejection; being unreachable, slow, or refused credentials is an outage
/// and is never counted against a message.
/// </summary>
public sealed partial class HttpOutboxTransport(
    IHttpClientFactory httpClientFactory,
    IOptions<OutboxOptions> options,
    ILogger<HttpOutboxTransport> logger)
    : IOutboxTransport
{
    /// <summary>Name of the <see cref="HttpClient"/> the transport uses (tests replace its handler).</summary>
    public const string ClientName = "erp-outbox";

    private const int MaxReasonLength = 500;

    public async Task<DeliveryOutcome> SendAsync(string destination, IReadOnlyList<OutboxMessage> messages, CancellationToken cancellationToken)
    {
        if (!options.Value.Destinations.TryGetValue(destination, out var configuration)
            || !Uri.TryCreate(configuration.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            return DeliveryOutcome.Unavailable($"Destination '{destination}' is not configured.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, configuration.Path))
        {
            Content = BuildBody(messages),
        };
        request.Headers.Add(ErpHeaders.InternalApiKey, configuration.ApiKey);

        try
        {
            using var client = httpClientFactory.CreateClient(ClientName);
            client.Timeout = configuration.Timeout;

            using var response = await client.SendAsync(request, cancellationToken);
            return await InterpretAsync(destination, response, messages, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            return DeliveryOutcome.Unavailable($"{destination} is unreachable: {exception.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DeliveryOutcome.Unavailable($"{destination} did not answer in time.");
        }
    }

    private async Task<DeliveryOutcome> InterpretAsync(
        string destination,
        HttpResponseMessage response,
        IReadOnlyList<OutboxMessage> messages,
        CancellationToken cancellationToken)
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.OK:
                return await ReadVerdictsAsync(destination, response, messages, cancellationToken);

            case HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity:
                // The whole batch is malformed: that is the messages' fault, so it counts against them.
                var reason = $"{destination} rejected the batch ({(int)response.StatusCode}): {await ReadSnippetAsync(response, cancellationToken)}";
                return DeliveryOutcome.Completed(messages.ToDictionary(
                    message => message.EventId,
                    _ => new MessageOutcome(MessageDisposition.Rejected, reason)));

            case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                LogCredentialsRejected(logger, destination, (int)response.StatusCode);
                return DeliveryOutcome.Unavailable($"{destination} refused the internal API key ({(int)response.StatusCode}). Check Outbox:Destinations:{destination}:ApiKey.");

            default:
                return DeliveryOutcome.Unavailable($"{destination} answered {(int)response.StatusCode}.");
        }
    }

    private static async Task<DeliveryOutcome> ReadVerdictsAsync(
        string destination,
        HttpResponseMessage response,
        IReadOnlyList<OutboxMessage> messages,
        CancellationToken cancellationToken)
    {
        ActivityEventBatchResult? batch;
        try
        {
            batch = await response.Content.ReadFromJsonAsync<ActivityEventBatchResult>(ActivityJson.Options, cancellationToken);
        }
        catch (JsonException)
        {
            batch = null;
        }

        // The destination answers once per event, in the order sent; the verdicts are matched by position.
        if (batch is null || batch.Results.Count != messages.Count)
        {
            return DeliveryOutcome.Unavailable($"{destination} sent an unreadable or incomplete answer.");
        }

        var verdicts = new Dictionary<Guid, MessageOutcome>();
        for (var index = 0; index < messages.Count; index++)
        {
            var result = batch.Results[index];
            verdicts[messages[index].EventId] = result.Status == ActivityEventStatus.Rejected
                ? new MessageOutcome(MessageDisposition.Rejected, result.Reason ?? "Rejected.")
                : new MessageOutcome(MessageDisposition.Delivered);
        }

        return DeliveryOutcome.Completed(verdicts);
    }

    private static ByteArrayContent BuildBody(IReadOnlyList<OutboxMessage> messages)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("events");
            foreach (var message in messages)
            {
                writer.WriteRawValue(message.Payload);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        var content = new ByteArrayContent(stream.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    private static async Task<string> ReadSnippetAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        return text.Length <= MaxReasonLength ? text : text[..MaxReasonLength];
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Destination {Destination} refused the internal API key with status {Status}. Events are kept and will be retried; fix the key configuration.")]
    private static partial void LogCredentialsRejected(ILogger logger, string destination, int status);
}
