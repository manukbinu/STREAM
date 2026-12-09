using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Identity.Domain.Organization;

/// <summary>
/// How the time of a change at the source is kept in a copy. The database keeps microseconds and one offset (UTC); the source's clock has finer ticks and any
/// offset. Both sides of "is this newer than what I hold?" are brought to the same form first, so an event delivered a second time is never mistaken for a
/// newer one by a fraction of a microsecond that the database rounded away.
/// </summary>
public static class OrgSourceTime
{
    private const long TicksPerMicrosecond = 10;

    public static DateTimeOffset Normalize(DateTimeOffset value)
    {
        var ticks = value.UtcTicks;
        return new DateTimeOffset(ticks - (ticks % TicksPerMicrosecond), TimeSpan.Zero);
    }
}

/// <summary>
/// Identity's copy of a company that Administration owns. It has the same id as the company, so the people assigned to it have real foreign keys, and it
/// holds only what Identity needs: the name and code to show, and whether the company may be worked in. Administration sends every change of a company; the
/// copy keeps whichever change is newest (events may arrive twice or out of order) and is never deleted: a company that was deleted at its source is marked,
/// so it can be restored and its assignments are not lost. The source audits the company, so the copy is not audited.
/// </summary>
[NotAudited]
public sealed class OrgCompany : AuditableEntity
{
    private OrgCompany()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    /// <summary>The company was deleted at its source. The copy stays, so a restore brings everything back.</summary>
    public bool IsSourceDeleted { get; private set; }

    /// <summary>When the source made the change this copy shows (to the microsecond). A change that is not newer than this is not applied.</summary>
    public DateTimeOffset SourceChangedAt { get; private set; }

    /// <summary>The company may be worked in: it is switched on and not deleted.</summary>
    public bool IsUsable => IsActive && !IsSourceDeleted;

    public static OrgCompany CreateCopy(long id, string code, string name, bool isActive, bool isSourceDeleted, DateTimeOffset changedAt) => new()
    {
        Id = id,
        Code = code,
        Name = name,
        IsActive = isActive,
        IsSourceDeleted = isSourceDeleted,
        SourceChangedAt = OrgSourceTime.Normalize(changedAt),
    };

    /// <summary>
    /// Takes the state the source reports, if it is newer than the one held. An equal or older change is ignored: the copy already shows it or something
    /// later. Whatever the change was (created, updated, deleted, restored, sent again), the copy becomes what the event says.
    /// </summary>
    /// <returns>Whether the copy changed.</returns>
    public bool Apply(string code, string name, bool isActive, bool isSourceDeleted, DateTimeOffset changedAt)
    {
        var at = OrgSourceTime.Normalize(changedAt);
        if (at <= SourceChangedAt)
        {
            return false;
        }

        Code = code;
        Name = name;
        IsActive = isActive;
        IsSourceDeleted = isSourceDeleted;
        SourceChangedAt = at;
        return true;
    }
}

/// <summary>
/// Identity's copy of a branch that Administration owns, with the same id. A branch never moves to another company. See <see cref="OrgCompany"/>.
/// The company is <see cref="OrgCompanyId"/> and not <c>CompanyId</c> on purpose: <c>CompanyId</c> is the platform's scope column, stamped and filtered by the
/// data layer, and this is not one. It is Identity's own reference to its copy of the company, whichever company the caller is working in.
/// </summary>
[NotAudited]
public sealed class OrgBranch : AuditableEntity
{
    private OrgBranch()
    {
    }

    /// <summary>The copy of the company the branch belongs to. Never changes.</summary>
    public long OrgCompanyId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public bool IsSourceDeleted { get; private set; }

    public DateTimeOffset SourceChangedAt { get; private set; }

    public bool IsUsable => IsActive && !IsSourceDeleted;

    public static OrgBranch CreateCopy(long id, long companyId, string code, string name, bool isActive, bool isSourceDeleted, DateTimeOffset changedAt) => new()
    {
        Id = id,
        OrgCompanyId = companyId,
        Code = code,
        Name = name,
        IsActive = isActive,
        IsSourceDeleted = isSourceDeleted,
        SourceChangedAt = OrgSourceTime.Normalize(changedAt),
    };

    /// <summary>Takes the state the source reports, if it is newer than the one held. See <see cref="OrgCompany.Apply"/>.</summary>
    /// <returns>Whether the copy changed.</returns>
    public bool Apply(string code, string name, bool isActive, bool isSourceDeleted, DateTimeOffset changedAt)
    {
        var at = OrgSourceTime.Normalize(changedAt);
        if (at <= SourceChangedAt)
        {
            return false;
        }

        Code = code;
        Name = name;
        IsActive = isActive;
        IsSourceDeleted = isSourceDeleted;
        SourceChangedAt = at;
        return true;
    }
}

/// <summary>
/// A person may work in a company (every branch of it, including branches added later, when <see cref="OrgBranchId"/> is null) or in one branch of it. A person's
/// rows for one company are either one row with no branch or one row per branch. The change is recorded as an activity by whoever makes it, not as a row change
/// (like <c>UserRole</c>). The names say what they refer to (Identity's copies): <c>CompanyId</c> and <c>BranchId</c> are the platform's scope columns, which this
/// is not.
/// </summary>
[NotAudited]
public sealed class UserOrgAccess : AuditableEntity
{
    private UserOrgAccess()
    {
    }

    public long UserId { get; private set; }

    public long OrgCompanyId { get; private set; }

    /// <summary>The one branch this row gives; null gives every branch of the company, present and future.</summary>
    public long? OrgBranchId { get; private set; }

    public bool CoversAllBranches => OrgBranchId is null;

    /// <summary>Every branch of the company.</summary>
    public static UserOrgAccess ToCompany(long userId, long companyId) => new() { UserId = userId, OrgCompanyId = companyId };

    /// <summary>One branch of the company.</summary>
    public static UserOrgAccess ToBranch(long userId, long companyId, long branchId) => new() { UserId = userId, OrgCompanyId = companyId, OrgBranchId = branchId };
}
