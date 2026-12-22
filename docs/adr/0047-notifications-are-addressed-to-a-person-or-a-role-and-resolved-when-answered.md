# 0047. Notifications are addressed to a person or a role, decided when they are read, and answered once

Status: Accepted (2026-12-12). Changed since by [`0066`](0066-one-mailbox-sends-to-suppliers-and-is-read-for-what-they-answer.md): one notification may be addressed to several roles, and only a request for approval is resolved by whoever answers it; and by [`0068`](0068-rfqs-and-supplier-quotations-name-a-supplier-by-id-and-name.md): a notice about a quotation names its supplier.

## Decision

**A notification is a row (`notifications`), addressed to one person or to a role, and who that is is decided when it is read.** An RFQ that is submitted makes one row for the role that approves it, not one per member: a person who is given the role later still sees a request that is waiting, and one who loses it stops seeing it, with nothing to copy, back-fill or clean. An RFQ that is approved or returned makes one row for the person who made it. A row names the company and the branch it is about (`target_company_id`, `target_branch_id`) and the record it is about (the RFQ), a stable kind (`rfq.submitted`, `rfq.approved`, `rfq.returned`), a title, a body, and the route the application opens (`/operations/rfqs?view=12`). It is written in the same save as the status change, so what a person is told and what happened cannot disagree, and a change that is refused tells nobody. It is not written to the activity log: the status change that made it is.

**It is not a company's data, so it has no company filter, and the reading is the filter.** A person reads their notifications across the companies they work in, so the table carries the audit columns and none of the platform's scope columns; the scope rules forbid declaring `company_id` by hand, and the plain `target_company_id` and `target_branch_id` are read by no query filter. `GET /api/v1/me/notifications` (and `unread-count`, `POST {id}/read`, `POST read-all`) is personal (`[Authorize]`, `[IgnoreOrgContext]`, routed to Administration by its own gateway route, like `/me/working-context`): it shows a person what is addressed to them or to a role in their security snapshot, in a company they may use, and in a branch they may use when it names one, that has not been answered. What a person may not see is not there for them (a 404), never forbidden.

**A request is answered once and leaves every list at once.** A notification addressed to a role is resolved (`resolved_at`) when somebody approves or returns the RFQ, in the same save; a resolved request is on nobody's list, so the second approver finds nothing left to do. A notice to a person is only read. Reading is per person (`notification_reads`, unique by notification and person), so one holder reading a request does not mark it read for the others.

**The bell asks for a count.** The count is one cheap query (the unread ones in scope); the application asks every minute, and nothing is pushed. Live delivery, e-mail copies and other kinds of notification are not part of this.

## Consequences

Notifications accumulate (they are never deleted by a person); a later clean-up job may remove old read ones. What a notification says never names a supplier: the body of an RFQ's request names the customer, the title and who submitted it.
