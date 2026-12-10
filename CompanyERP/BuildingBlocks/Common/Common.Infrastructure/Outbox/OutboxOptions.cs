using CompanyERP.Contracts.Activity;
using CompanyERP.Contracts.Organization;

namespace CompanyERP.Common.Infrastructure.Outbox;

/// <summary>Configuration under <c>Outbox</c>.</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>Whether this process runs the dispatcher. Tests turn it off and drive it by hand.</summary>
    public bool Enabled { get; set; } = true;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Messages delivered per request.</summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>How long a claimed message is reserved. If the process dies mid-delivery, the message is retried after this.</summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Rejections after which a message is parked instead of retried.</summary>
    public int MaxRejections { get; set; } = 5;

    /// <summary>Wait after a rejection, multiplied by the number of rejections so far.</summary>
    public TimeSpan RejectionBackoff { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Longest pause after the destination was unreachable. The pause doubles from 2 seconds up to this.</summary>
    public TimeSpan MaxOutageBackoff { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>The oldest undelivered message may be this old before the health check reports a lag.</summary>
    public TimeSpan LagWarningThreshold { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Delivered messages are physically deleted after this many days.</summary>
    public int RetentionDays { get; set; } = 14;

    /// <summary>The most this service waits before it tells the Audit service how its outbox stands (<see cref="SourceStatusReport"/>), whether or not anything changed.</summary>
    public TimeSpan StatusReportInterval { get; set; } = SourceStatusRules.ReportInterval;

    /// <summary>How often the service looks at whether a report is due. A look costs nothing unless a delivery round noted trouble or the interval is over.</summary>
    public TimeSpan StatusCheckInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a report may take before it is given up on. Short on purpose: a report is never worth waiting for.</summary>
    public TimeSpan StatusTimeout { get; set; } = TimeSpan.FromSeconds(5);

    public Dictionary<string, OutboxDestinationOptions> Destinations { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The destinations that hear about a change of this kind of organizational record (<see cref="OrgEntities"/>): every configured destination
    /// whose <see cref="OutboxDestinationOptions.Entities"/> names it, except the audit service, which is told about activity and nothing else. A change
    /// nobody subscribes to is not queued at all, so a destination is never sent what it cannot read.
    /// </summary>
    public IEnumerable<string> OrgDestinationsFor(string entity) =>
        Destinations
            .Where(destination => !string.Equals(destination.Key, OutboxDestinations.Audit, StringComparison.OrdinalIgnoreCase) && destination.Value.Subscribes(entity))
            .Select(destination => destination.Key);
}

public sealed class OutboxDestinationOptions
{
    public const int MinimumApiKeyLength = 32;

    /// <summary>The destination service's <em>internal</em> address, for example <c>http://localhost:7203</c>.</summary>
    public string? BaseUrl { get; set; }

    public string Path { get; set; } = "/internal/v1/activity-events";

    /// <summary>Where the service reports how its outbox stands, on the Audit service's internal address; only the <c>audit</c> destination is reported to.</summary>
    public string StatusPath { get; set; } = InternalRoutes.SourceStatus;

    /// <summary>The key the destination accepts in <c>X-Internal-Api-Key</c>. A secret: user-secrets or an environment variable.</summary>
    public string? ApiKey { get; set; }

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The organizational records this destination is told about (<see cref="OrgEntities"/>: <c>company</c>, <c>branch</c>, <c>financial-year</c>,
    /// <c>financial-period</c>). Left out, it is the companies and branches, which is what Identity keeps a copy of, so Identity never receives a
    /// financial year or period. A service that keeps a copy of the periods names them here. (It is null, not the default list, when nothing is
    /// configured: a configured array is added to what a property already holds, so a default list would make the configured one longer.)
    /// </summary>
    public string[]? Entities { get; set; }

    /// <summary>Whether this destination is told about this kind of record.</summary>
    public bool Subscribes(string entity) =>
        (Entities ?? [.. OrgEntities.DefaultSubscription]).Contains(entity, StringComparer.OrdinalIgnoreCase);
}
