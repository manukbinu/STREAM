using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Audit.Domain.Activity;

/// <summary>
/// The latest thing a source service said about the events it still has to deliver: one row per service, replaced by the next report (the Audit service
/// writes it with a single upsert, so two reports at once cannot make two rows). It is operational data, not history, so unlike the log itself it may be
/// updated; the database role has that privilege on this table and on no other. It is not itself audited.
/// </summary>
[NotAudited]
public sealed class SourceStatus : AuditableEntity
{
    private SourceStatus()
    {
    }

    /// <summary>The service that reported (a value of <c>ServiceNames</c>). Unique among live rows.</summary>
    public string Service { get; private set; } = string.Empty;

    /// <summary>Events the service had waiting for the Audit service when it reported.</summary>
    public int Pending { get; private set; }

    /// <summary>Events refused for good and kept for somebody to look at.</summary>
    public int Parked { get; private set; }

    public long OldestPendingSeconds { get; private set; }

    /// <summary>When the service last delivered an event, as it knew it. Null when it did not know.</summary>
    public DateTimeOffset? LastDeliveredAt { get; private set; }

    /// <summary>When the report <em>arrived</em>, by the Audit service's own clock: a sender whose clock is wrong cannot hide its silence by it.</summary>
    public DateTimeOffset ReportedAt { get; private set; }
}
