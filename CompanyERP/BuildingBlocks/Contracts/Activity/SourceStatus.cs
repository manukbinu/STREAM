namespace CompanyERP.Contracts.Activity;

/// <summary>
/// What a service says about its own outbox of activity events: how many are waiting to reach the Audit service, how many were refused for good and are parked,
/// how old the oldest waiting one is, and when something was last delivered. Each service sends it to the Audit service (<see cref="InternalRoutes.SourceStatus"/>)
/// from the same process that delivers its events, at least every thirty seconds and sooner when the backlog changes. The Audit service keeps the latest one per
/// service, so the Activity Log screen can say that a source is behind, which a log that only holds what arrived cannot say about itself.
/// </summary>
/// <param name="Service">A value of <see cref="ServiceNames"/>.</param>
/// <param name="Pending">Events waiting to be delivered (including the ones that are being retried).</param>
/// <param name="Parked">Events the Audit service refused repeatedly: kept, alerted on, and delivered again once they are re-queued, never dropped.</param>
/// <param name="OldestPendingSeconds">How long the oldest waiting event has been waiting, in whole seconds; 0 when nothing is waiting.</param>
/// <param name="LastDeliveredAt">When an event was last delivered, as far as the sender still knows (delivered events are purged after a retention period). Null when none is known.</param>
/// <param name="ReportedAt">When the sender made the report, from its own clock. The Audit service judges silence by its own clock, never by this one.</param>
public sealed record SourceStatusReport(
    string Service,
    int Pending,
    int Parked,
    long OldestPendingSeconds,
    DateTimeOffset? LastDeliveredAt,
    DateTimeOffset ReportedAt);

/// <summary>
/// The rules that say a source is behind, written once so the sender (which reports early when the answer is about to change) and the receiver (which decides it)
/// cannot disagree.
/// </summary>
public static class SourceStatusRules
{
    /// <summary>A waiting event older than this many seconds (five minutes) means the source is behind.</summary>
    public const long BehindOldestPendingSeconds = 5 * 60;

    /// <summary>A source that has not reported for this long (three minutes) while it has events in the log is silent, and so behind: its process is down or cannot reach the Audit service.</summary>
    public static readonly TimeSpan SilenceLimit = TimeSpan.FromMinutes(3);

    /// <summary>The most a source waits before it reports again, whether or not anything changed.</summary>
    public static readonly TimeSpan ReportInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Whether a source is behind: an event is parked, or the oldest waiting one has waited more than five minutes, or the source has gone quiet for more than three minutes
    /// although the log holds events of its own. A source that has never reported is not judged (there is nothing to be late against); one that reports and has
    /// nothing waiting is fine, however long ago it last delivered.
    /// </summary>
    /// <param name="hasEvents">The log holds at least one event from this source.</param>
    /// <param name="silentFor">How long ago the last report was received, by the receiver's clock; null when there never was one.</param>
    public static bool IsBehind(int parked, long oldestPendingSeconds, bool hasEvents, TimeSpan? silentFor) =>
        parked > 0
        || oldestPendingSeconds > BehindOldestPendingSeconds
        || (hasEvents && silentFor is { } silence && silence > SilenceLimit);
}
