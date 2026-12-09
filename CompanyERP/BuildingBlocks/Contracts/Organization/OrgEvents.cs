namespace CompanyERP.Contracts.Organization;

/// <summary>What happened to a company or branch. The receiver acts on <see cref="Created"/> (the creator is given access) and otherwise only keeps its copy current.</summary>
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
}

/// <summary>
/// A company or a branch as it now is, sent by Administration (who owns them) to every service that keeps a copy (Identity, for access assignments).
/// Self-contained, and safe to receive twice or out of order: the receiver applies it only if <see cref="OccurredAt"/> is newer than what it holds.
/// The same shape serves companies and branches, so one endpoint and one batch format carry both.
/// </summary>
/// <param name="EventId">Unique per event; a repeated delivery is recognised by it.</param>
/// <param name="OccurredAt">When the change was saved, from the source's clock. The newest wins.</param>
/// <param name="Entity">A value of <see cref="OrgEntities"/>.</param>
/// <param name="Id">The company's or branch's id; the copy keeps the same id.</param>
/// <param name="CompanyId">For a branch, its company. For a company, its own id.</param>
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
    long ChangedBy);

/// <summary>The body of a delivery: <c>{ "events": [ ... ] }</c>, the same envelope the outbox transport uses for every destination.</summary>
public sealed record OrgChangedBatch(IReadOnlyList<OrgChangedEvent> Events);
