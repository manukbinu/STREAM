using System.Text.Json;

namespace CompanyERP.Audit.Application.Querying;

/// <summary>
/// One line of the activity log, as a list shows it. The names of the company, the branch and the financial period are the ones the writer of the entry
/// put in its labels (<see cref="ActivityLabels"/>) when it knew them, and are absent otherwise: this service never asks another one.
/// </summary>
public record ActivityItem
{
    public required long Id { get; init; }

    public required DateTimeOffset ActivityDateTime { get; init; }

    public long? UserId { get; init; }

    public string? Username { get; init; }

    public long? CompanyId { get; init; }

    public string? CompanyName { get; init; }

    public long? BranchId { get; init; }

    public string? BranchName { get; init; }

    public long? FinancialPeriodId { get; init; }

    public string? FinancialPeriodName { get; init; }

    public required string ActivityType { get; init; }

    public string? Module { get; init; }

    public string? Section { get; init; }

    public string? Entity { get; init; }

    public string? RecordId { get; init; }

    public required string ActionDescription { get; init; }

    public required string SourceService { get; init; }
}

/// <summary>An entry in the history of one record: the line, and the names of the properties it changed (every property, for the entry that made or removed the record).</summary>
public sealed record ActivityHistoryItem : ActivityItem
{
    public required IReadOnlyList<string> ChangedProperties { get; init; }
}

/// <summary>One entry in full: the line, the values before and after as JSON objects, everything the writer added, and where the request came from.</summary>
public sealed record ActivityDetail : ActivityItem
{
    public required Guid EventId { get; init; }

    public JsonElement? OldValues { get; init; }

    public JsonElement? NewValues { get; init; }

    public JsonElement? AdditionalMetadata { get; init; }

    public string? IpAddress { get; init; }

    public string? Browser { get; init; }

    public string? Device { get; init; }

    public string? RequestId { get; init; }

    public string? CorrelationId { get; init; }
}

/// <summary>
/// A page of the log, newest first. A cursor is given only when there is something more in that direction: <see cref="OlderCursor"/> to read on towards the past,
/// <see cref="NewerCursor"/> to read back towards the present. There are no page numbers and no total: neither is cheap to know of a log that only grows.
/// </summary>
public sealed record ActivityPage(IReadOnlyList<ActivityItem> Items, string? OlderCursor, string? NewerCursor);

/// <summary>What the screen offers to filter by: the types the platform knows, and the values the log holds.</summary>
public sealed record ActivityMeta(
    IReadOnlyList<string> ActivityTypes,
    IReadOnlyList<string> Modules,
    IReadOnlyList<string> Sections,
    IReadOnlyList<string> Entities,
    IReadOnlyList<string> SourceServices);

/// <summary>Whether one source service is getting its events to the log, as of its latest report.</summary>
/// <param name="LastEventAt">The time of the latest event of this service in the log; absent when it has none.</param>
/// <param name="ReportedAt">When its latest report arrived.</param>
/// <param name="Behind">Events are parked, or have waited too long, or the service has gone quiet (see <c>SourceStatusRules</c>).</param>
public sealed record SourceView(
    string Service,
    int Pending,
    int Parked,
    long OldestPendingSeconds,
    DateTimeOffset? LastEventAt,
    DateTimeOffset ReportedAt,
    bool Behind);
