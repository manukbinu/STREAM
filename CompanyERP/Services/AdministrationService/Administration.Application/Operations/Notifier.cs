using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Makes the notifications that go with a change, in the same save as the change: what a person is told and the thing they are told about cannot disagree, and a change that is refused tells
/// nobody anything. A request for a role is made once and read by each holder (see <see cref="Notification"/>); it is answered once, and leaves every list.
/// </summary>
internal sealed class Notifier(IAdministrationDb db, TimeProvider time)
{
    public const string RfqRecord = "Rfq";

    public void ToRole(long roleId, long companyId, long? branchId, string kind, string title, string? body, string link, long rfqId) =>
        db.Notifications.Add(Notification.ForRole(roleId, companyId, branchId, kind, title, body, link, RfqRecord, rfqId));

    public void ToUser(long userId, long companyId, long? branchId, string kind, string title, string? body, string link, long rfqId) =>
        db.Notifications.Add(Notification.ForUser(userId, companyId, branchId, kind, title, body, link, RfqRecord, rfqId));

    /// <summary>The requests about this RFQ that are waiting for a role are answered: none is on anybody's list any more.</summary>
    public async Task ResolveRequestsAsync(long rfqId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var waiting = await db.Notifications
            .Where(notification => notification.RecordType == RfqRecord && notification.RecordId == rfqId && notification.RoleId != null && notification.ResolvedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var notification in waiting)
        {
            notification.Resolve(now);
        }
    }

    /// <summary>Where a notification about an RFQ takes the person: the RFQ in its list, opened.</summary>
    public static string LinkTo(long rfqId) => $"/operations/rfqs?view={rfqId}";
}
