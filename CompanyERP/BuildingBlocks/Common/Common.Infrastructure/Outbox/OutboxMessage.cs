using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Common.Infrastructure.Outbox;

public enum OutboxStatus : short
{
    /// <summary>Waiting to be delivered (or to be retried).</summary>
    Pending = 0,

    /// <summary>The destination has it. Purged after the retention period.</summary>
    Delivered = 1,

    /// <summary>The destination refused it repeatedly. Kept, alerted on, and can be re-queued; never dropped.</summary>
    Parked = 2,
}

public static class OutboxMessageTypes
{
    public const string ActivityRecorded = "activity.recorded";

    /// <summary>A company or branch changed (<c>OrgChangedEvent</c>); Administration sends it to Identity.</summary>
    public const string OrgChanged = "org.changed";
}

/// <summary>
/// One event waiting to be delivered to another service. It is written in the same transaction as the business change it
/// describes, so the event exists if and only if the change committed. It is itself not audited (that would loop).
/// </summary>
[NotAudited]
public sealed class OutboxMessage : AuditableEntity
{
    private const int MaxErrorLength = 1000;

    private OutboxMessage()
    {
    }

    /// <summary>Unique per destination: delivering the same event twice is harmless because the receiver stores it once.</summary>
    public Guid EventId { get; private set; }

    /// <summary>Key under <c>Outbox:Destinations</c> in configuration.</summary>
    public string Destination { get; private set; } = string.Empty;

    public string Type { get; private set; } = string.Empty;

    /// <summary>The event as JSON.</summary>
    public string Payload { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; private set; }

    public OutboxStatus Status { get; private set; }

    /// <summary>How many times the destination <em>rejected</em> it. An outage does not count.</summary>
    public int Attempts { get; private set; }

    /// <summary>Not before this time. Also acts as a lease while a dispatcher is working on the message.</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public static OutboxMessage Create(Guid eventId, string destination, string type, string payload, DateTimeOffset occurredAt) =>
        new()
        {
            EventId = eventId,
            Destination = destination,
            Type = type,
            Payload = payload,
            OccurredAt = occurredAt,
            Status = OutboxStatus.Pending,
            NextAttemptAt = occurredAt,
        };

    /// <summary>Takes the message for delivery: it will not be picked up again before <paramref name="leaseUntil"/>.</summary>
    public void Claim(DateTimeOffset leaseUntil) => NextAttemptAt = leaseUntil;

    /// <summary>Gives it back without counting an attempt (the destination was unreachable, not unhappy with the message).</summary>
    public void Release(DateTimeOffset retryAt) => NextAttemptAt = retryAt;

    public void MarkDelivered(DateTimeOffset now)
    {
        Status = OutboxStatus.Delivered;
        ProcessedAt = now;
        LastError = null;
    }

    /// <summary>Counts a rejection. Returns true when it was the last allowed one and the message is now parked.</summary>
    public bool RegisterRejection(string reason, int maxRejections, DateTimeOffset retryAt)
    {
        Attempts++;
        LastError = reason.Length <= MaxErrorLength ? reason : reason[..MaxErrorLength];

        if (Attempts >= maxRejections)
        {
            Status = OutboxStatus.Parked;
            return true;
        }

        NextAttemptAt = retryAt;
        return false;
    }

    /// <summary>Puts a parked message back in the queue, for example after the receiver's bug was fixed.</summary>
    public void Requeue(DateTimeOffset now)
    {
        Status = OutboxStatus.Pending;
        Attempts = 0;
        LastError = null;
        NextAttemptAt = now;
    }
}
