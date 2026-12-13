using CompanyERP.SharedKernel.Entities;

namespace CompanyERP.Administration.Domain.Notifications;

/// <summary>What a notification is about, as a stable code a screen can pick an icon by.</summary>
public static class NotificationKinds
{
    /// <summary>An RFQ is waiting for approval: addressed to a role, resolved by whoever decides it.</summary>
    public const string RfqSubmitted = "rfq.submitted";

    /// <summary>An RFQ was approved: addressed to the person who made it.</summary>
    public const string RfqApproved = "rfq.approved";

    /// <summary>An RFQ was sent back, with a reason: addressed to the person who made it.</summary>
    public const string RfqReturned = "rfq.returned";
}

/// <summary>
/// Something a person is told inside the application. It is addressed to one person (<see cref="UserId"/>) or to everybody who holds a role (<see cref="RoleId"/>), and who that is, is
/// decided when it is read, not when it is made: a person given the role later still sees a request that is waiting, and nothing is copied for each person. It names the company and the branch it
/// is about (a person sees it only where they may work) and the record it is about. A request addressed to a role is <em>resolved</em> by whoever answers it, and then leaves everybody's list at
/// once; a notice to a person is only read.
/// <para>
/// It is not a company's data (a person reads their notifications across the companies they work in), so it carries <see cref="TargetCompanyId"/> and <see cref="TargetBranchId"/> as plain
/// columns, which no query filter reads. It is bookkeeping about work that is logged elsewhere (the status change that made it), so it is not written to the activity log.
/// </para>
/// </summary>
[NotAudited]
public sealed class Notification : AuditableEntity
{
    public const int MaxKind = 40;
    public const int MaxTitle = 200;
    public const int MaxBody = 1000;
    public const int MaxLink = 300;
    public const int MaxRecordType = 40;

    private Notification()
    {
    }

    public long TargetCompanyId { get; private set; }

    /// <summary>The branch it is about; null when it is about the company as a whole.</summary>
    public long? TargetBranchId { get; private set; }

    /// <summary>The person it is for, or null when it is for a role.</summary>
    public long? UserId { get; private set; }

    /// <summary>The role it is for, or null when it is for a person.</summary>
    public long? RoleId { get; private set; }

    public string Kind { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public string? Body { get; private set; }

    /// <summary>Where the application takes the person: a route with what it opens (<c>/operations/rfqs?view=12</c>).</summary>
    public string? Link { get; private set; }

    public string? RecordType { get; private set; }

    public long? RecordId { get; private set; }

    /// <summary>When a request that was addressed to a role was answered. Until then it is on every holder's list.</summary>
    public DateTimeOffset? ResolvedAt { get; private set; }

    public static Notification ForUser(long userId, long companyId, long? branchId, string kind, string title, string? body, string? link, string? recordType, long? recordId) =>
        Make(companyId, branchId, kind, title, body, link, recordType, recordId, userId, null);

    public static Notification ForRole(long roleId, long companyId, long? branchId, string kind, string title, string? body, string? link, string? recordType, long? recordId) =>
        Make(companyId, branchId, kind, title, body, link, recordType, recordId, null, roleId);

    /// <summary>Answers the request: it leaves every list. A notice to a person, and one already answered, are left as they are.</summary>
    public bool Resolve(DateTimeOffset at)
    {
        if (RoleId is null || ResolvedAt is not null)
        {
            return false;
        }

        ResolvedAt = at;
        return true;
    }

    private static Notification Make(long companyId, long? branchId, string kind, string title, string? body, string? link, string? recordType, long? recordId, long? userId, long? roleId) => new()
    {
        TargetCompanyId = companyId,
        TargetBranchId = branchId,
        UserId = userId,
        RoleId = roleId,
        Kind = Cut(kind, MaxKind)!,
        Title = Cut(title, MaxTitle)!,
        Body = Cut(body, MaxBody),
        Link = Cut(link, MaxLink),
        RecordType = Cut(recordType, MaxRecordType),
        RecordId = recordId,
    };

    private static string? Cut(string? text, int max) => text is null ? null : text.Length <= max ? text : text[..max];
}

/// <summary>That one person has read one notification. A request for a role is read by each person on their own.</summary>
[NotAudited]
public sealed class NotificationRead : AuditableEntity
{
    private NotificationRead()
    {
    }

    public long NotificationId { get; private set; }

    public long UserId { get; private set; }

    public DateTimeOffset ReadAt { get; private set; }

    public static NotificationRead Of(long notificationId, long userId, DateTimeOffset at) => new() { NotificationId = notificationId, UserId = userId, ReadAt = at };
}
