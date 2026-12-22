# 0065. A product certificate is picked on an RFQ line, and the supplier is told its code, name and description

Status: Accepted (2026-12-18). Asked for by the client: "there should be a menu named product certificates in the procurement basic section", with code, name, description, main group, sub group (both multiple), remarks and status, to be selected for the products on the RFQ's Items tab and sent to the supplier. The client chose which certificates a line offers and what the supplier is told. Builds on 0043 (Procurement's masters belong to the company), 0049 (the enquiry) and 0055/0056 (product groups).

## Context

A customer often asks for the goods with certificates: a CE mark, an ISO certificate, a mill test certificate. Nothing in the application held them, so a person could only write them into a line's specification, where they could not be listed, reused or checked.

## Decision

**A certificate is a Procurement master of the company** (`product_certificates`, Procurement > Basic > Product Certificate), like a unit of measure: no branch, no financial period. It has a code (letters, digits, hyphens or underscores) and a name, each one of the company's among live ones, a description, the company's own remarks, and a status. Its groups are one link table (`product_certificate_groups`) holding main groups and sub groups, entered as two multiple choices.

**Which certificates a product is offered** (`CertificateCoverage`, one pure rule): a certificate with **no group is for every product**; otherwise it is for a product listed under a main group it names (whatever the sub group) or under a sub group it names. A product listed under no group is offered only the certificates that name none. A line with no item yet, and no group for the item it will make, is offered every certificate. `GET /procurement/product-certificates/options?itemId=` (or `productGroupId=`) applies the rule, and any signed-in person may ask it, as for the other dropdowns.

**A line asks for certificates** (`rfq_line_certificates`, up to 30). They are part of the line: they can be chosen only while the RFQ is Draft or Returned, so what is approved includes them, and a change is logged through the RFQ with the codes. The server refuses a certificate that is *new on a line* unless it is switched on and for that line's product (`rfq.certificate_unavailable`, `rfq.certificate_not_for_item`); one the line already has stays, whatever became of it, so that a later change to a certificate or a group never blocks saving an RFQ. A list left out of a save leaves the line's certificates as they are. The line window takes off what is not for the item when the person changes the item, and says which.

**What the supplier is told**: the code, name and description, in a "Certificates required" column of the sheet's Excel and PDF files, only on a sheet that asks for some. The remarks are **never** sent: they are not read by the enquiry at all. The words that go to the supplier are searched for the customer's name like every other word, and a match is warned about before sending.

**What cannot be deleted.** A certificate that a line of a live RFQ asks for is made inactive instead. A main group or sub group that certificates are for cannot be deleted either: a certificate that lost its only group would suddenly be for every product.

## Consequences

The permissions of the new page are ordinary ones, so the System Administrator role receives them from the seed, and other roles only when someone grants them. RFQs approved or sent before this have no certificates and cannot be given any.
