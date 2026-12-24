using CompanyERP.Administration.Application.Abstractions;
using CompanyERP.Administration.Domain.Notifications;
using CompanyERP.Administration.Domain.Operations;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Administration.Application.Operations;

/// <summary>
/// Makes the notifications that go with a change, in the same save as the change: what a person is told and the thing they are told about cannot disagree, and a change that is refused tells
/// nobody anything. A request for a role is made once and read by each holder (see <see cref="Notification"/>); it is answered once, and leaves every list. A notice to several roles is made once too, so
/// that a person who holds two of them is told once.
/// </summary>
internal sealed class Notifier(IAdministrationDb db, TimeProvider time)
{
    public const string RfqRecord = "Rfq";
    public const string QuotationRecord = "SupplierQuotation";
    public const string CostSheetRecord = "CostSheet";
    public const string ProposalRecord = "Proposal";

    public void ToRole(long roleId, long companyId, long? branchId, string kind, string title, string? body, string link, long rfqId) =>
        db.Notifications.Add(Notification.ForRole(roleId, companyId, branchId, kind, title, body, link, RfqRecord, rfqId));

    public void ToUser(long userId, long companyId, long? branchId, string kind, string title, string? body, string link, long rfqId) =>
        db.Notifications.Add(Notification.ForUser(userId, companyId, branchId, kind, title, body, link, RfqRecord, rfqId));

    /// <summary>Tells everybody who holds any of these roles about a supplier's quotation. With no role chosen, nobody is told.</summary>
    public void ToRolesAboutQuotation(IReadOnlyCollection<long> roleIds, long companyId, long? branchId, string kind, string title, string? body, long quotationId)
    {
        if (roleIds.Count > 0)
        {
            db.Notifications.Add(Notification.ForRoles(roleIds, companyId, branchId, kind, title, body, LinkToQuotation(quotationId), QuotationRecord, quotationId));
        }
    }

    /// <summary>Tells one person about a supplier's quotation.</summary>
    public void ToUserAboutQuotation(long userId, long companyId, long? branchId, string kind, string title, string? body, long quotationId) =>
        db.Notifications.Add(Notification.ForUser(userId, companyId, branchId, kind, title, body, LinkToQuotation(quotationId), QuotationRecord, quotationId));

    /// <summary>Tells everybody who holds any of these roles about the mailbox the suppliers answer to, which is no company's: it cannot be read, or holds a mail that could not be filed.</summary>
    public void ToRolesAboutMailbox(IReadOnlyCollection<long> roleIds, long companyId, long? branchId, string title, string? body, string link)
    {
        if (roleIds.Count > 0)
        {
            db.Notifications.Add(Notification.ForRoles(roleIds, companyId, branchId, NotificationKinds.QuotationInboxProblem, title, body, link, null, null));
        }
    }

    /// <summary>Asks everybody who holds this role about a cost sheet. What it says holds no amount and no percentage: a notification is read outside the cost sheet too.</summary>
    public void ToRoleAboutCostSheet(long roleId, CostSheet sheet, string kind, string title, string? body) =>
        db.Notifications.Add(Notification.ForRole(roleId, sheet.CompanyId, sheet.BranchId, kind, title, body, LinkToCostSheet(sheet.Id), CostSheetRecord, sheet.Id));

    /// <summary>Tells one person about a cost sheet, with no amount and no percentage either.</summary>
    public void ToUserAboutCostSheet(long userId, CostSheet sheet, string kind, string title, string? body) =>
        db.Notifications.Add(Notification.ForUser(userId, sheet.CompanyId, sheet.BranchId, kind, title, body, LinkToCostSheet(sheet.Id), CostSheetRecord, sheet.Id));

    /// <summary>Tells one person about a proposal to a customer. It names the customer and the proposal, and holds no amount, no address and nothing of what was written.</summary>
    public void ToUserAboutProposal(long userId, Proposal proposal, string kind, string title, string? body) =>
        db.Notifications.Add(Notification.ForUser(userId, proposal.CompanyId, proposal.BranchId, kind, title, body, LinkToProposal(proposal.Id), ProposalRecord, proposal.Id));

    /// <summary>The requests to approve this RFQ that are waiting for a role are answered: none is on anybody's list any more. Notices about the RFQ are left: they are read, not answered.</summary>
    public Task ResolveRequestsAsync(long rfqId, CancellationToken cancellationToken) => ResolveAsync(NotificationKinds.RfqSubmitted, RfqRecord, rfqId, cancellationToken);

    /// <summary>The same for the requests to approve this cost sheet.</summary>
    public Task ResolveCostSheetRequestsAsync(long costSheetId, CancellationToken cancellationToken) =>
        ResolveAsync(NotificationKinds.CostSheetSubmitted, CostSheetRecord, costSheetId, cancellationToken);

    private async Task ResolveAsync(string kind, string recordType, long recordId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var waiting = await db.Notifications
            .Where(notification =>
                notification.Kind == kind
                && notification.RecordType == recordType
                && notification.RecordId == recordId
                && notification.RoleIds != null
                && notification.ResolvedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var notification in waiting)
        {
            notification.Resolve(now);
        }
    }

    /// <summary>Where a notification about an RFQ takes the person: the RFQ in its list, opened.</summary>
    public static string LinkTo(long rfqId) => $"/operations/rfqs?view={rfqId}";

    /// <summary>Where a notification about the mailbox takes the person: the settings of the RFQs, which say how the reading of replies stands.</summary>
    public const string LinkToMailbox = "/operations/rfq-settings";

    /// <summary>Where a notification about a cost sheet takes the person: the cost sheet in its list, opened.</summary>
    public static string LinkToCostSheet(long costSheetId) => $"/operations/cost-sheets?view={costSheetId}";

    /// <summary>Where a notification about a proposal takes the person: the proposal in its list, opened.</summary>
    public static string LinkToProposal(long proposalId) => $"/operations/proposals?view={proposalId}";

    /// <summary>Where a notification about a supplier's quotation takes the person: the quotation in its list, opened.</summary>
    public static string LinkToQuotation(long quotationId) => $"/operations/supplier-quotations?view={quotationId}";
}
