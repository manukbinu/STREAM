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

    /// <summary>A supplier's quotation for an RFQ arrived: addressed to the person who made the RFQ and to the roles the company chose.</summary>
    public const string QuotationReceived = "quotation.received";

    /// <summary>An enquiry or a revision could not be delivered to a supplier: addressed to the person who sent it.</summary>
    public const string QuotationUndelivered = "quotation.undelivered";

    /// <summary>The mailbox the suppliers reply to cannot be read: addressed to the roles the company chose.</summary>
    public const string QuotationInboxProblem = "quotation.inbox_problem";

    /// <summary>A cost sheet is waiting for approval: addressed to a role, resolved by whoever decides it or by taking it back.</summary>
    public const string CostSheetSubmitted = "cost_sheet.submitted";

    /// <summary>A cost sheet was approved: addressed to the person who submitted it.</summary>
    public const string CostSheetApproved = "cost_sheet.approved";

    /// <summary>A cost sheet was sent back: addressed to the person who submitted it.</summary>
    public const string CostSheetReturned = "cost_sheet.returned";

    /// <summary>A customer wrote about a proposal: addressed to the person who sent it.</summary>
    public const string ProposalReplied = "proposal.replied";

    /// <summary>A proposal could not be delivered to the customer: addressed to the person who sent it.</summary>
    public const string ProposalUndelivered = "proposal.undelivered";
}

/// <summary>
/// Something a person is told inside the application. It is addressed to one person (<see cref="UserId"/>), to everybody who holds one of a few roles (<see cref="RoleIds"/>), or to both, and who that
/// is, is decided when it is read, not when it is made: a person given the role later still sees a request that is waiting, and nothing is copied for each person. One it reaches in two ways is told
/// once. It names the company and the branch it is about (a person sees it only where they may work) and the record it is about. A request addressed to a role is <em>resolved</em> by whoever
/// answers it, and then leaves everybody's list at once; a notice is only read, by each person on their own.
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

    /// <summary>The person it is for, or null when it is for roles alone.</summary>
    public long? UserId { get; private set; }

    /// <summary>The roles it is for (each once, never an empty list), or null when it is for a person alone. Whoever holds any of them is told, once.</summary>
    public long[]? RoleIds { get; private set; }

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
        ForRoles([roleId], companyId, branchId, kind, title, body, link, recordType, recordId);

    /// <summary>One notification for everybody who holds any of these roles.</summary>
    /// <exception cref="ArgumentException">There is no role: it would be for nobody.</exception>
    public static Notification ForRoles(IReadOnlyCollection<long> roleIds, long companyId, long? branchId, string kind, string title, string? body, string? link, string? recordType, long? recordId)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        if (roleIds.Count == 0)
        {
            throw new ArgumentException("A notification for roles names at least one.", nameof(roleIds));
        }

        return Make(companyId, branchId, kind, title, body, link, recordType, recordId, null, [.. roleIds.Distinct().Order()]);
    }

    /// <summary>One notification for a person and for everybody who holds any of these roles: the person is told once, also when they hold one of them. With no role it is for the person alone.</summary>
    public static Notification ForUserAndRoles(
        long userId,
        IReadOnlyCollection<long> roleIds,
        long companyId,
        long? branchId,
        string kind,
        string title,
        string? body,
        string? link,
        string? recordType,
        long? recordId)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        return Make(companyId, branchId, kind, title, body, link, recordType, recordId, userId, roleIds.Count == 0 ? null : [.. roleIds.Distinct().Order()]);
    }

    /// <summary>Answers the request: it leaves every list. A notice to a person, and one already answered, are left as they are.</summary>
    public bool Resolve(DateTimeOffset at)
    {
        if (RoleIds is null || ResolvedAt is not null)
        {
            return false;
        }

        ResolvedAt = at;
        return true;
    }

    private static Notification Make(long companyId, long? branchId, string kind, string title, string? body, string? link, string? recordType, long? recordId, long? userId, long[]? roleIds) => new()
    {
        TargetCompanyId = companyId,
        TargetBranchId = branchId,
        UserId = userId,
        RoleIds = roleIds,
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
