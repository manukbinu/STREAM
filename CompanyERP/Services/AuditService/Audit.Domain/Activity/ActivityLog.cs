using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Audit.Domain.Activity;

/// <summary>
/// One entry of the centralized activity log. Rows are only ever appended: the application role has no UPDATE or DELETE
/// privilege and a trigger refuses both for everyone, so history cannot be rewritten through normal operations. The standard
/// audit columns exist (every table has them) but <c>created_by</c> is always the system identity: the person who acted is
/// <see cref="UserId"/>.
/// </summary>
[NotAudited]
public sealed class ActivityLog : AuditableEntity
{
    private ActivityLog()
    {
    }

    /// <summary>Unique with <see cref="SourceService"/>: the same event delivered twice is stored once.</summary>
    public Guid EventId { get; private set; }

    public string SourceService { get; private set; } = string.Empty;

    public long? UserId { get; private set; }

    public string? Username { get; private set; }

    public long? CompanyId { get; private set; }

    public long? BranchId { get; private set; }

    /// <summary>
    /// The financial period the entry belongs to: that of the record that changed, of the year or period that was opened or closed, or the new
    /// context of a context change. Empty when it does not apply. No foreign key: the log lives in its own database and records what was.
    /// </summary>
    public long? FinancialPeriodId { get; private set; }

    public string ActivityType { get; private set; } = string.Empty;

    public string? ModuleName { get; private set; }

    public string? SectionName { get; private set; }

    public string? EntityName { get; private set; }

    public string? RecordId { get; private set; }

    public string ActionDescription { get; private set; } = string.Empty;

    /// <summary>JSON object of the previous values.</summary>
    public string? OldValues { get; private set; }

    /// <summary>JSON object of the new values.</summary>
    public string? NewValues { get; private set; }

    public DateTimeOffset ActivityDateTime { get; private set; }

    public string? IpAddress { get; private set; }

    public string? BrowserInformation { get; private set; }

    public string? DeviceInformation { get; private set; }

    public string? RequestId { get; private set; }

    public string? CorrelationId { get; private set; }

    public string? AdditionalMetadata { get; private set; }
}
