using System.Net.Http.Json;
using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Common.Infrastructure.Persistence.Interceptors;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Activity;
using CompanyERP.SharedKernel.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CompanyERP.Common.Infrastructure.Outbox;

/// <summary>What an outbox looked like at one moment, as far as deciding whether it is worth telling the Audit service again.</summary>
public readonly record struct OutboxStatusSample(int Pending, int Parked, long OldestPendingSeconds);

/// <summary>
/// When a service tells the Audit service how its outbox stands: always at the end of the reporting interval, so a silent service is a service that is down, and early,
/// but not more often than every few seconds, when what it would say has changed in a way that matters. Pure, so the rules are tested without a clock or a database.
/// </summary>
public static class OutboxStatusPolicy
{
    /// <summary>The least time between two reports, however much changes: a flood of changes is one report.</summary>
    public static readonly TimeSpan MinimumSpacing = TimeSpan.FromSeconds(2);

    /// <summary>
    /// A change that matters to somebody reading the Activity Log screen: something was parked or the parked ones were put back; the backlog appeared or went away; the
    /// oldest waiting event crossed the age at which a source counts as behind (<see cref="SourceStatusRules.BehindOldestPendingSeconds"/>), either way; or the number
    /// waiting at least doubled or halved (and by ten or more), which is a backlog building up or draining and not a trickle.
    /// </summary>
    public static bool IsMaterial(OutboxStatusSample previous, OutboxStatusSample current)
    {
        if (previous.Parked != current.Parked)
        {
            return true;
        }

        if ((previous.Pending == 0) != (current.Pending == 0))
        {
            return true;
        }

        if ((previous.OldestPendingSeconds > SourceStatusRules.BehindOldestPendingSeconds) != (current.OldestPendingSeconds > SourceStatusRules.BehindOldestPendingSeconds))
        {
            return true;
        }

        var difference = Math.Abs(current.Pending - previous.Pending);
        return difference >= 10 && (current.Pending >= previous.Pending * 2L || current.Pending * 2L <= previous.Pending);
    }

    /// <summary>Whether to report now: the interval is over, or (not sooner than <see cref="MinimumSpacing"/>) the status changed in a way that matters.</summary>
    /// <param name="sinceLastAttempt">How long ago the last report was tried; null if none was.</param>
    /// <param name="interval">The reporting interval.</param>
    /// <param name="previous">What the last report said; null if none was made.</param>
    /// <param name="current">What the outbox looks like now.</param>
    public static bool IsDue(TimeSpan? sinceLastAttempt, TimeSpan interval, OutboxStatusSample? previous, OutboxStatusSample current)
    {
        if (sinceLastAttempt is not { } elapsed || elapsed >= interval || previous is not { } before)
        {
            return true;
        }

        return elapsed >= MinimumSpacing && IsMaterial(before, current);
    }
}

/// <summary>
/// Tells the Audit service how this service's outbox of activity events stands (<see cref="SourceStatusReport"/>): how many events wait, how many are parked, how old the
/// oldest is, when one was last delivered. The log cannot say that it is missing events, so the sender says so. It reports at least every thirty seconds and early when the
/// backlog changes materially (<see cref="OutboxStatusPolicy"/>). A report that cannot be made is noted at debug level and nothing else: it never delays, and is never needed
/// by, the delivery of an event. Only the events for the Audit service count: this is about whether the log is complete.
/// </summary>
public sealed partial class OutboxStatusReporter<TContext>(
    IServiceScopeFactory scopes,
    IHttpClientFactory httpClientFactory,
    IOptions<OutboxOptions> options,
    PersistenceSettings settings,
    TimeProvider timeProvider,
    ILogger<OutboxStatusReporter<TContext>> logger)
    where TContext : ErpDbContext
{
    private readonly Lock _gate = new();
    private DateTimeOffset? _lastAttemptAt;
    private OutboxStatusSample? _lastReported;
    private bool _somethingHappened;
    private bool _inTrouble;

    /// <summary>
    /// Notes that a round of delivery went in a way the Audit service may want to hear about soon: a refusal, a parking, an outage that goes on, and the first round that delivers
    /// again after any of them. Cheap; the next look decides. Rounds that deliver as they should note nothing, so a service that works costs nothing here.
    /// </summary>
    public void Observe(DispatchSummary summary)
    {
        var trouble = summary.Parked > 0 || summary.Rejected > 0 || summary.Unavailable > 0 || summary.Paused > 0;

        lock (_gate)
        {
            if (trouble)
            {
                _inTrouble = true;
                _somethingHappened = true;
            }
            else if (_inTrouble && summary.Delivered > 0)
            {
                _inTrouble = false;
                _somethingHappened = true;
            }
        }
    }

    /// <summary>Looks at the outbox when it is time (the interval is over, or a round noted something) and reports when the rules say so. Says whether a report was made and accepted.</summary>
    public async Task<bool> ReportIfDueAsync(CancellationToken cancellationToken = default)
    {
        if (!TryGetDestination(out var destination, out var baseUri))
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        DateTimeOffset? lastAttemptAt;
        OutboxStatusSample? lastReported;
        bool happened;
        lock (_gate)
        {
            lastAttemptAt = _lastAttemptAt;
            lastReported = _lastReported;
            happened = _somethingHappened;
            _somethingHappened = false;
        }

        TimeSpan? since = lastAttemptAt is { } attempted ? now - attempted : null;
        var interval = options.Value.StatusReportInterval;

        // Nothing to look at yet: the interval is not over and no round noted anything. (The look is a few queries, which a quiet service does not make.)
        if (since is { } elapsed && elapsed < interval && !happened)
        {
            return false;
        }

        var status = await ReadAsync(cancellationToken);
        var sample = new OutboxStatusSample(status.Pending, status.Parked, status.OldestPendingSeconds);
        if (!OutboxStatusPolicy.IsDue(since, interval, lastReported, sample))
        {
            return false;
        }

        lock (_gate)
        {
            _lastAttemptAt = now;
        }

        var sent = await SendAsync(destination, baseUri, status, cancellationToken);
        if (sent)
        {
            lock (_gate)
            {
                _lastReported = sample;
            }
        }

        return sent;
    }

    /// <summary>The outbox as it is now, for the Audit service: only the events that are on their way to it.</summary>
    public async Task<SourceStatusReport> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrgContext>().SetSystem(SystemScopeReasons.HealthCheck);
        var database = scope.ServiceProvider.GetRequiredService<TContext>();

        var messages = database.Set<OutboxMessage>().AsNoTracking().Where(message => message.Destination == OutboxDestinations.Audit);
        var pending = await messages.CountAsync(message => message.Status == OutboxStatus.Pending, cancellationToken);
        var parked = await messages.CountAsync(message => message.Status == OutboxStatus.Parked, cancellationToken);
        var oldest = await messages.Where(message => message.Status == OutboxStatus.Pending).MinAsync(message => (DateTimeOffset?)message.OccurredAt, cancellationToken);
        var lastDelivered = await messages.Where(message => message.Status == OutboxStatus.Delivered).MaxAsync(message => message.ProcessedAt, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var oldestSeconds = oldest is null ? 0 : Math.Max(0, (long)(now - oldest.Value).TotalSeconds);

        return new SourceStatusReport(settings.ServiceName, pending, parked, oldestSeconds, lastDelivered, now);
    }

    private bool TryGetDestination(out OutboxDestinationOptions destination, out Uri baseUri)
    {
        baseUri = null!;
        if (options.Value.Destinations.TryGetValue(OutboxDestinations.Audit, out var configured)
            && Uri.TryCreate(configured.BaseUrl, UriKind.Absolute, out var parsed)
            && configured.ApiKey is { Length: > 0 })
        {
            destination = configured;
            baseUri = parsed;
            return true;
        }

        destination = null!;
        return false;
    }

    private async Task<bool> SendAsync(OutboxDestinationOptions destination, Uri baseUri, SourceStatusReport status, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, destination.StatusPath))
            {
                Content = JsonContent.Create(status, options: ActivityJson.Options),
            };
            request.Headers.Add(ErpHeaders.InternalApiKey, destination.ApiKey);

            using var client = httpClientFactory.CreateClient(HttpOutboxTransport.ClientName);
            client.Timeout = options.Value.StatusTimeout;

            using var response = await client.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            LogNotAccepted(logger, OutboxDestinations.Audit, (int)response.StatusCode);
            return false;
        }
        catch (HttpRequestException exception)
        {
            LogNotSent(logger, OutboxDestinations.Audit, exception.Message);
            return false;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogNotSent(logger, OutboxDestinations.Audit, "no answer in time");
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "The outbox status could not be reported to {Destination}: {Reason}. Delivery is not affected.")]
    private static partial void LogNotSent(ILogger logger, string destination, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "{Destination} did not accept the outbox status report (HTTP {Status}). Delivery is not affected.")]
    private static partial void LogNotAccepted(ILogger logger, string destination, int status);
}
