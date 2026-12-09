using System.Text.Json.Serialization;

namespace CompanyERP.Contracts.Organization;

/// <summary>What happened to a company, branch, financial year or financial period. The receiver acts on <see cref="Created"/> (the creator is given access) and otherwise only keeps its copy current.</summary>
public enum OrgChangeKind
{
    Created = 0,
    Updated = 1,
    Deleted = 2,
    Restored = 3,

    /// <summary>The current state, re-sent to rebuild a copy. Never creates access.</summary>
    Synced = 4,
}

/// <summary>Which table the event is about.</summary>
public static class OrgEntities
{
    public const string Company = "company";
    public const string Branch = "branch";

    /// <summary>A financial year (Stage 5B). Sent only to the destinations that subscribe to it: Identity does not.</summary>
    public const string FinancialYear = "financial-year";

    /// <summary>A financial period (Stage 5B). A service with period-scoped data keeps a copy of these, which is what its posting checks read.</summary>
    public const string FinancialPeriod = "financial-period";

    /// <summary>What a destination is told about when its configuration does not say: the companies and branches, which is all Identity keeps a copy of.</summary>
    public static IReadOnlyList<string> DefaultSubscription { get; } = [Company, Branch];
}

/// <summary>
/// A company or a branch as it now is, sent by Administration (who owns them) to every service that keeps a copy (Identity, for access assignments).
/// Self-contained, and safe to receive twice or out of order: the receiver applies it only if <see cref="OccurredAt"/> is newer than what it holds.
/// The same shape serves companies and branches, so one endpoint and one batch format carry both.
/// </summary>
/// <param name="EventId">Unique per event; a repeated delivery is recognised by it.</param>
/// <param name="OccurredAt">When the change was saved, from the source's clock. The newest wins.</param>
/// <param name="Entity">A value of <see cref="OrgEntities"/>.</param>
/// <param name="Id">The company's, branch's, year's or period's id; the copy keeps the same id.</param>
/// <param name="CompanyId">For a branch, year or period, its company. For a company, its own id.</param>
/// <param name="IsActive">Whether it is switched on.</param>
/// <param name="IsDeleted">Whether it was soft-deleted. A deleted row is still sent, so the copy hides it and can bring it back.</param>
/// <param name="ChangedBy">The person who made the change; for <see cref="OrgChangeKind.Created"/> the person who is given access.</param>
public sealed record OrgChangedEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string Entity,
    OrgChangeKind Change,
    long Id,
    long CompanyId,
    string Code,
    string Name,
    bool IsActive,
    bool IsDeleted,
    long ChangedBy)
{
    // What only a financial year or period has. Added to the event without changing what a company or branch says: they are left out of the JSON when
    // they are empty, so a receiver that knows only companies and branches reads exactly what it always read.

    /// <summary>The first day of a financial year or period.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? StartDate { get; init; }

    /// <summary>The last day of a financial year or period.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? EndDate { get; init; }

    /// <summary><c>Draft</c>, <c>Open</c>, <c>Closed</c> or <c>Locked</c>: where the year or period stands. Only <c>Open</c> accepts transactions.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Status { get; init; }

    /// <summary>A period's number within its year (1 for the first).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SequenceNumber { get; init; }

    /// <summary>The year a period belongs to.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? FinancialYearId { get; init; }
}

/// <summary>The body of a delivery: <c>{ "events": [ ... ] }</c>, the same envelope the outbox transport uses for every destination.</summary>
public sealed record OrgChangedBatch(IReadOnlyList<OrgChangedEvent> Events);
