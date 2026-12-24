# 0074. Whoever made an RFQ is told when a supplier's quotation for it arrives

Status: Accepted (2026-12-24). Asked for by the client: "when the supplier quotation arrives the rfq created person should get a notification that the supplier quotation for the rfq from the supplier is arrived including the supplier name". Changes 0066, where only the roles a company chooses were told and with none chosen nobody was, and 0047, where a notification was for a person or for roles.

## Decision

**The person who made the RFQ is always told, on the bell, of each answer of a supplier that is filed by the reading of the mailbox**, a later one and one to a revision included. The roles chosen in RFQ Settings are told as well. The person who made it is `rfqs.created_by`, as for an RFQ that is approved or returned.

**The notice says what arrived, for which RFQ and from whom**: "Supplier quotation for RFQ-26-00012 arrived from SED-V921 · COMEM S.p.A." (a revision is named after the RFQ's number). It names the supplier by its ID and name (0068) and never by an address. When the supplier cannot be told from the mail, it says so instead of naming one.

**It is one notification, for the person and the roles together** (`Notification.ForUserAndRoles`; `ck_notifications_addressee`: a person, or roles, or both). Two rows would tell somebody twice who made the RFQ and holds a chosen role. Each still reads it on their own.

## Consequences

- Where a person may work is judged when the notice is read, as before: whoever made the RFQ and no longer works in its branch does not see it. To open the quotation they need the right to see Supplier Quotation.
- A quotation that a person adds by hand tells nobody: nothing arrived.
- Every mail a supplier sends about the RFQ is told of in these words, also one that holds a question and no price; the text below says whether prices were read.
- A problem with the mailbox, and a mail that cannot be placed, are still told to the chosen roles only: they belong to no one RFQ.
