# 0072. An item's window names a supplier by its ID and name

Status: Accepted (2026-12-24). Asked for by the client: "in the item master supplier tab there is only supplier code showing, show the supplier name also with it in dropdown". Supersedes, for the Item window, the rule of 0043, 0063 and 0068 that a supplier is shown there by its ID only.

## Decision

**The Suppliers tab of the Item window names a supplier "SED-V921 · COMEM S.p.A."**, as RFQs do (0068): in the search that names a supplier for the item, in the table under it, in the window for what a supplier is approved for, and in "Who is asked about this item". The search finds a supplier by its ID or its name. The screen writes the label in one place, `supplierLabel` in `@erp/core`.

**`GET /operations/suppliers/id-options` stays open to any signed-in person, so it tells the name only to somebody who may view, create or edit items, or view suppliers.** Anybody else is answered IDs alone, and a search by name finds nothing for them.

**Nothing else of a supplier is shown there**: no e-mail address, telephone number, address or contacts.

**Unchanged, by ID only:** the vendor list's own report, file names and the whole activity log, for the reasons given in 0068. The list of items names no supplier at all.

## Consequences

- Whoever may open an item now sees the names of its suppliers; that was the point of the request.
- The name is read when it is shown and copied nowhere, so a supplier that is renamed is renamed everywhere.
