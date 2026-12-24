# 0073. An item's suppliers are listed with the one named last first

Status: Accepted (2026-12-24). Asked for by the client: a supplier that is added with items picked in its own window should be in the table of suppliers of each of those items. Changes, for this one list, the rule of 0062 that the lists inside a record's window keep the order they had.

## What was found

The supplier was in those tables already. The Supplier window's Items table and the Item window's Suppliers table are the same rows (0043), written in the save that adds the supplier. It was not seen there: the item's table was in the order of the supplier IDs, and an ID the company gives itself (`SED-…`) comes after every vendor number of the approved vendor list (0058). The new supplier was the last row, of up to 132, in a table that scrolls.

## Decision

**The Suppliers tab of the Item window lists the supplier named last first**, whichever window named it. The order is the moment the link was made (`item_suppliers.created_at`), newest first, then the supplier ID (`ItemReads.DetailAsync`). Suppliers named in one save, such as the ones an import of the vendor list names, share its moment and so keep the order of their IDs. A supplier picked in the Item window goes to the top of the table at once, under the box it was picked in.

**The Supplier window says what its Items table does**: that saving puts the supplier on the Suppliers tab of each item listed, and, after a supplier is added with items, on how many it now is ("Supplier added. It is now on the Suppliers tab of 3 items.").

**What does not change.** Only the items picked one by one are written. A supplier that deals in a manufacturer, a main group or a sub group is not put on the items under it: it is asked when an item names nobody (0043, 0063). "Who is asked about this item", the RFQ's Suppliers tab and the activity log keep the order of the IDs.

## Consequences

- No migration: the moment was always kept, so the suppliers named before this are in the new order too.
- A supplier taken off an item and named again is a new row, and is at the top.
- `ProcurementMastersTests.An_item_lists_the_supplier_named_last_first_whichever_window_named_it_and_the_ones_named_in_one_save_by_their_ids` holds the order.
