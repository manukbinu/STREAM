# 0068. RFQs and supplier quotations name a supplier by its ID and name

Status: Accepted (2026-12-22). Asked for by the client: "in the RFQ and response also show the supplier name with the supplier id". Supersedes, for RFQs and what follows from them, the rule of 0043, 0044, 0047, 0049, 0050 and 0063 that a supplier other than a manufacturer is shown by its ID only. Changed since by [`0072`](0072-an-items-window-names-a-supplier-by-id-and-name.md): the Item window names a supplier by its ID and name too.

## Decision

**In an RFQ, its enquiries and its supplier quotations a supplier is named "SED-V921 · COMEM S.p.A."**, the way a manufacturer already is (`ManufacturerLabel.Of` on the server, `supplierLabel` on the screen): on the RFQ's lines and Suppliers tab, on the printed RFQ, in the list and window of supplier quotations and what is printed or exported from it, in the notices about a quotation, and among the deleted quotations. The sheet a supplier receives carries its own name beside its ID. Whoever may open an RFQ now sees the names of the suppliers it is sent to; that was the point of the request.

**Nothing else about a supplier is shown there.** Its e-mail address, telephone number, address and contacts appear in no answer, list, file, file name, notice or log entry of an RFQ. The one exception is the mail itself: a quotation's Mails tab shows whom a mail came from (0067).

**Unchanged, by ID only:** the item's window and list, the item picker, the vendor list's own report, and **the whole activity log**. The log is read by people who have no right to suppliers, is kept for ever and cannot be corrected, so it goes on naming a supplier by its ID. The dashboard still counts suppliers and names none (0064). File names keep the ID (`RFQ-26-00012-SED-V921.xlsx`): they travel outside.

## Consequences

- The name is read when it is shown and is copied nowhere, so a supplier that is renamed is renamed everywhere.
- `ItemSupplierDetail`, which the item's window shares, still has no name in it; the RFQ's own answers carry one (`supplierName`). A new screen that works with items follows the old rule, one that works with RFQs this one.
- The tests that searched every answer of an RFQ for a supplier's name now expect it there, and still search for the address, the telephone number and the contact.
