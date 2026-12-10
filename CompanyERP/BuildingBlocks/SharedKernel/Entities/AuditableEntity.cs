using System.Text.Json;
using CompanyERP.SharedKernel.Results;

namespace CompanyERP.SharedKernel.Entities;

public interface ISoftDeletable
{
    bool IsDeleted { get; }

    DateTimeOffset? DeletedAt { get; }

    long? DeletedBy { get; }
}

/// <summary>
/// Base of every table in the platform. It carries the eight standard columns (<c>id</c>, <c>created_by</c>, <c>created_at</c>,
/// <c>modified_by</c>, <c>modified_at</c>, <c>deleted_by</c>, <c>deleted_at</c>, <c>is_deleted</c>), so a new table cannot leave
/// them out. Application code never sets them: the persistence layer stamps them on save (see <c>ErpSaveChangesInterceptor</c>).
/// All timestamps are UTC.
/// </summary>
public abstract class AuditableEntity : Entity, ISoftDeletable
{
    public long CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public long? ModifiedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public long? DeletedBy { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public bool IsDeleted { get; private set; }

    /// <summary>Called by the persistence layer when the row is inserted.</summary>
    public void MarkCreated(long userId, DateTimeOffset now)
    {
        CreatedBy = userId;
        CreatedAt = now;
    }

    /// <summary>Called by the persistence layer when the row is updated.</summary>
    public void MarkModified(long userId, DateTimeOffset now)
    {
        ModifiedBy = userId;
        ModifiedAt = now;
    }

    /// <summary>Called by the persistence layer when the row is "deleted": the row stays, flagged.</summary>
    public void MarkDeleted(long userId, DateTimeOffset now)
    {
        IsDeleted = true;
        DeletedBy = userId;
        DeletedAt = now;
    }

    /// <summary>
    /// Brings a soft-deleted row back, unless a business rule forbids it (override <see cref="CanBeRestored"/>). The persistence
    /// layer notices the change and records who restored it and when. Load a deleted row with <c>IncludeDeleted()</c> first.
    /// </summary>
    public Result Restore()
    {
        if (!IsDeleted)
        {
            return Result.Success();
        }

        var allowed = CanBeRestored();
        if (allowed.IsFailure)
        {
            return allowed;
        }

        IsDeleted = false;
        DeletedBy = null;
        DeletedAt = null;
        return Result.Success();
    }

    /// <summary>Business rule hook: return a failure to forbid restoring this kind of record (or this particular one).</summary>
    protected virtual Result CanBeRestored() => Result.Success();

    // ---- Named activities ------------------------------------------------------------------------------------------------

    private List<RaisedActivity>? _raised;

    /// <summary>Whether the entity has raised an activity that has not been written yet.</summary>
    public bool HasRaisedActivities => _raised is { Count: > 0 };

    /// <summary>
    /// Raises a named activity (<c>Close</c>, <c>Lock</c>, <c>Approve</c>): one entry in the activity log, written in the same save as the change
    /// that goes with it. The method that changes a status calls this, so the change and its entry cannot be separated; mark the status
    /// property <see cref="RecordedByActivityAttribute"/> so the generic update does not record it a second time.
    /// </summary>
    /// <param name="activityType">One of the well-known activity names.</param>
    /// <param name="description">What happened, in a sentence a person can read.</param>
    /// <param name="oldValues">What changed, before: an object whose properties become the flat JSON of the entry.</param>
    /// <param name="newValues">What changed, after.</param>
    /// <param name="details">Anything else worth keeping with the entry, such as the reason for a reopening.</param>
    /// <param name="financialPeriodId">The financial period the activity is about, when it is about one.</param>
    /// <param name="module">Files the entry under this module instead of the entity's own (<see cref="ActivityScopeAttribute"/>); give <paramref name="section"/> with it, or none.</param>
    /// <param name="section">See <paramref name="module"/>.</param>
    protected void Raise(
        string activityType,
        string description,
        object? oldValues = null,
        object? newValues = null,
        object? details = null,
        long? financialPeriodId = null,
        string? module = null,
        string? section = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(activityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        (_raised ??= []).Add(new RaisedActivity(
            activityType,
            description,
            ToElement(oldValues),
            ToElement(newValues),
            ToElement(details),
            financialPeriodId,
            module,
            section));
    }

    /// <summary>Called by the persistence layer when the entity is saved: hands over what was raised, and forgets it.</summary>
    public IReadOnlyList<RaisedActivity> TakeRaisedActivities()
    {
        if (_raised is not { Count: > 0 })
        {
            return [];
        }

        var taken = _raised;
        _raised = null;
        return taken;
    }

    private static JsonElement? ToElement(object? value) =>
        value is null ? null : JsonSerializer.SerializeToElement(value, RaisedActivity.Json);
}
