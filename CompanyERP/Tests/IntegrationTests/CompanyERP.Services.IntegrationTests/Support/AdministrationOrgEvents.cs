using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Activity;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>What Administration's outbox sent to the <c>identity</c> destination: the request as it arrived, and the events in it.</summary>
public sealed record OrgEventDelivery(string Path, string? ApiKey, IReadOnlyList<JsonElement> Events);

/// <summary>How the stand-in for Identity's <c>/internal/v1/org-events</c> answers.</summary>
public enum OrgEventsAnswer
{
    /// <summary>Takes every event and says so, one verdict each (as Identity does).</summary>
    Accept,

    /// <summary>Is unreachable: the connection is refused, so the outbox must pause and keep everything.</summary>
    Down,

    /// <summary>Judges every event invalid, one verdict each: the outbox must count a rejection against each.</summary>
    RejectEach,

    /// <summary>Is up but cannot take the batch yet (a copy it needs does not exist): 503, which the outbox treats as an outage, not a rejection.</summary>
    NotYet,

    /// <summary>Passes the request on to the real Identity of the platform.</summary>
    RealIdentity,
}

/// <summary>
/// Where Administration's outbox delivers the changes of companies and branches in the tests. By default it is a stand-in for Identity's internal
/// endpoint that records exactly what it receives (path, key, events) and takes everything, like the real one; a test can make it refuse, or pass the
/// request on to the real Identity. The tests of the Administration service do not depend on how far Identity's ingestion has got.
/// </summary>
public sealed class OrgEventsDestination(Func<HttpMessageHandler> realIdentity) : HttpMessageHandler
{
    private readonly ConcurrentQueue<OrgEventDelivery> _deliveries = new();
    private readonly ConcurrentQueue<OrgEventDelivery> _attempts = new();
    private readonly Lazy<HttpMessageInvoker> _identity = new(() => new HttpMessageInvoker(realIdentity(), disposeHandler: false));

    /// <summary>What it does with the next request. A test that changes it puts it back.</summary>
    public OrgEventsAnswer Answer { get; set; } = OrgEventsAnswer.Accept;

    /// <summary>Every request it was sent, in order, whatever it answered: what the outbox tried.</summary>
    public IReadOnlyList<OrgEventDelivery> Attempts => [.. _attempts];

    /// <summary>The requests it took (answered with a verdict for each event, or passed on to the real Identity), in order: what Identity has been told.</summary>
    public IReadOnlyList<OrgEventDelivery> Deliveries => [.. _deliveries];

    /// <summary>Every event it took, flattened, in order.</summary>
    public IReadOnlyList<JsonElement> Events => [.. _deliveries.SelectMany(delivery => delivery.Events)];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var apiKey = request.Headers.TryGetValues(ErpHeaders.InternalApiKey, out var keys) ? keys.SingleOrDefault() : null;
        var events = ReadEvents(body);

        var delivery = new OrgEventDelivery(request.RequestUri!.AbsolutePath, apiKey, events);
        _attempts.Enqueue(delivery);

        switch (Answer)
        {
            case OrgEventsAnswer.Down:
                throw new HttpRequestException("Connection refused (simulated outage of Identity).");

            case OrgEventsAnswer.NotYet:
                return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable);

            case OrgEventsAnswer.RealIdentity:
                _deliveries.Enqueue(delivery);
                return await _identity.Value.SendAsync(request, cancellationToken);
        }

        if (apiKey != ServiceFactory<IdentityApi>.InternalKey)
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized);
        }

        _deliveries.Enqueue(delivery);
        var status = Answer == OrgEventsAnswer.RejectEach ? ActivityEventStatus.Rejected : ActivityEventStatus.Accepted;
        var results = events
            .Select(evt => new ActivityEventResult(
                evt.TryGetProperty("eventId", out var id) ? id.GetGuid() : Guid.Empty,
                status,
                status == ActivityEventStatus.Rejected ? "refused by the test" : null))
            .ToList();

        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new ActivityEventBatchResult(results), options: ActivityJson.Options),
        };
    }

    private static List<JsonElement> ReadEvents(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("events", out var events)
                ? [.. events.EnumerateArray().Select(evt => evt.Clone())]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
