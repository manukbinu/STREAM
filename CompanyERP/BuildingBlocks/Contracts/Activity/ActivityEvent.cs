using System.Text.Json;

namespace CompanyERP.Contracts.Activity;

/// <summary>
/// One entry for the centralized activity log, as sent from a service's outbox to the Audit service. Everything the log shows is
/// here: who, where, what, on which record, the old and new values and how to find the request in the logs. The Audit service
/// assigns the <c>ActivityLogId</c> when it stores the event.
/// </summary>
public sealed record ActivityEvent
{
    /// <summary>Unique per event. The Audit service stores each (<see cref="SourceService"/>, <see cref="EventId"/>) once, so redelivery is harmless.</summary>
    public required Guid EventId { get; init; }

    /// <summary>The service that raised the event: a value from <see cref="ServiceNames"/>.</summary>
    public required string SourceService { get; init; }

    /// <summary>When it happened (UTC); becomes <c>ActivityDateTime</c>.</summary>
    public required DateTimeOffset OccurredAt { get; init; }

    public long? UserId { get; init; }

    public string? Username { get; init; }

    public long? CompanyId { get; init; }

    public long? BranchId { get; init; }

    /// <summary>
    /// The financial period the entry belongs to: the period of the record that changed, the year or period that was opened or closed, or the
    /// new context of a context change. Absent when it does not apply (a change to a company or a user).
    /// </summary>
    public long? FinancialPeriodId { get; init; }

    /// <summary>One of <see cref="ActivityTypes"/>.</summary>
    public required string ActivityType { get; init; }

    public string? ModuleName { get; init; }

    public string? SectionName { get; init; }

    public string? EntityName { get; init; }

    public string? RecordId { get; init; }

    public required string ActionDescription { get; init; }

    /// <summary>Flat JSON object of the previous values: changed properties on update, everything on delete.</summary>
    public JsonElement? OldValues { get; init; }

    /// <summary>Flat JSON object of the new values: changed properties on update, everything on create and restore.</summary>
    public JsonElement? NewValues { get; init; }

    public string? IpAddress { get; init; }

    public string? BrowserInformation { get; init; }

    public string? DeviceInformation { get; init; }

    public string? RequestId { get; init; }

    public string? CorrelationId { get; init; }

    public JsonElement? AdditionalMetadata { get; init; }
}

/// <summary>
/// A batch of events, in the order they were queued. Each event travels as raw JSON (the shape of <see cref="ActivityEvent"/>) so
/// that one malformed event is rejected on its own instead of failing the whole batch and dragging its neighbours down with it.
/// </summary>
public sealed record ActivityEventBatch(IReadOnlyList<JsonElement> Events);

public enum ActivityEventStatus
{
    /// <summary>Stored.</summary>
    Accepted = 0,

    /// <summary>Already stored earlier; nothing to do. Counts as delivered.</summary>
    Duplicate = 1,

    /// <summary>Invalid. Sending it again will not help.</summary>
    Rejected = 2,
}

public sealed record ActivityEventResult(Guid EventId, ActivityEventStatus Status, string? Reason = null);

/// <summary>One result per event, in the same order as the events were sent, so a single bad event never blocks the rest of its batch.</summary>
public sealed record ActivityEventBatchResult(IReadOnlyList<ActivityEventResult> Results);
