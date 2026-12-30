# 0075. An RFQ line is asked of whom its document and its item name, and never of a product group

Status: Accepted (2026-12-29). Asked for by the client: "in an rfq if the uploaded document have the manufacture or supplier name then only it should be taken in the rfq menu". Changes the rule of 0043 as 0056, 0060 and 0063 amended it (the first level with anybody in it won, and the sub group and the main group were the last two levels), and with it who an enquiry of 0049 is offered to.

## Context

The suppliers of a line were found through its item alone; what the customer's document said of the manufacturer was not looked at. An item with no suppliers and no dealers fell back to everybody linked to its product group. After the approved vendor list was loaded, that was more than a hundred suppliers for one lamp, nearly all of them unrelated to the maker the customer had asked for.

## Decision

**For each line of an RFQ, the manufacturer is the one its document names**, when the company has it: by the "Manufacturer number" detail, else by its exact name or another name of it (`ManufacturerLookup`, as when an item is made from a line). Otherwise it is the item's own manufacturers. A name that two manufacturers share is no answer: nothing is guessed.

**Asked are, all together: that manufacturer itself if it has an email address, the active suppliers that deal in it, and the suppliers the item names.** The client chose this over the named manufacturer alone, because a supplier somebody put on an item by hand is meant.

**A document that names a supplier that is no manufacturer** (one active supplier the person may see, by its exact name) asks that one, with the suppliers the item names, and the item's manufacturers are left out.

**The product groups never decide who is asked.** With nobody found the line shows nobody, the Suppliers tab lists it as not covered, and it says to name one. The client chose this over the group as a last resort.

The rule stays one pure place (`SupplierResolution`), fed by `SupplierResolver`, which now answers for lines as well as for items. The Item window shows the answer for a line that names no manufacturer, and says that a document that does comes first.

## Consequences

- Naming a supplier on an item no longer hides the dealers of its manufacturers: they are asked beside it. A supplier that should not be asked is unticked in the Suppliers tab.
- A manufacturer the document names that is switched off is not asked, and the item's other manufacturers do not take its place; its dealers are still asked.
- The groups a supplier deals in are kept as information, for the lists and for certificates; an item nobody is named for now needs a supplier or a manufacturer.
- What is on offer for an RFQ that is open changes with the rule. An enquiry that was saved or sent stays as it is.
- The wire words `sub_group` and `main_group` are gone; `document` and `several` are new. The database does not change.
