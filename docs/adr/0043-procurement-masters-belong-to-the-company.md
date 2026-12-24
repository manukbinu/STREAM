# 0043. Procurement's basic data belongs to the company, and who an item is asked of is decided by one rule

Status: Accepted (2026-12-12). Changed since by [`0068`](0068-rfqs-and-supplier-quotations-name-a-supplier-by-id-and-name.md): RFQs and supplier quotations name a supplier by its ID and name; the Item window does too since [`0072`](0072-an-items-window-names-a-supplier-by-id-and-name.md).

## Decision

**Procurement is a module of its own** (Procurement, after Operations in the menu), kept by the Administration service as Operations is (0041): `Procurement` folders in each layer, the `administration` schema, public URLs `/api/v1/procurement/...`. Its Basic section holds the **item** and the three lists an item picks from: **unit of measure**, **item category** and **manufacturer**. Activity, Report and Settings have no menus yet.

**Its basic data belongs to the company, not to a branch** (`CompanyEntity`), with no branch-wise switch. An RFQ is read in one branch and must find the unit, the manufacturer and the item whichever branch added them; a switch would have let the same item exist once per branch. It also keeps a trap out of the way: `BranchReach.PrepareWriteAsync` clears the selected branch, after which a branch record (an RFQ) could not be saved in the same transaction as a new master. Adding one needs a company and no branch. If a client later insists on branch-wise items, the choice moves to a settings row exactly as Operations has it; nothing else changes.

**A manufacturer in the United Arab Emirates may name its emirate.** The Manufacturer form asks for the emirate (one of the seven, the same reference list and rule as suppliers and customers) only when the country is the United Arab Emirates; it is optional there, and for any other country it is dropped, so changing the country takes it away. An emirate that is not one of the seven is refused (`manufacturer.emirate_unknown`). The list and its print and export show it, by name.

**Other names are rows of their own.** A unit or a manufacturer has aliases (EA is also Each, Pieces, PCS; COMEM is also COMEM S.p.A.), so that a customer's document is read by looking a word up, not by guessing. The code, the name and every alias of a unit (and the name and every alias of a manufacturer) must find one entry, so none belongs to two live entries. That is judged by the handler over live entries only: a deleted entry keeps its rows and gives up its names, and bringing it back is refused while another entry has taken one. Within one entry a name is held once, by a unique index.

**An item is known to a customer by a number of the customer's own** (`item_customer_codes`: customer and material number). A customer's number names one item, among live items only; restoring a deleted item looks again.

**Who an enquiry for an item goes to is one pure function** (`SupplierResolution`): the suppliers named on the item; if there are none, the suppliers that deal in the item's manufacturer; if none, those that deal in its category. Only the first level with anyone counts. A level has someone only through suppliers that can be asked, so the caller passes each level without the suppliers that are switched off, deleted, or that the person may not see: an item whose only named supplier has been switched off is asked of its manufacturer's suppliers, not of nobody. A supplier deals in manufacturers and categories through two link tables edited on the Supplier window (the Supplies tab).

**A supplier is shown by its ID and nothing else wherever a person works with items and, later, RFQs.** `GET /operations/suppliers/id-options` returns an ID and a code and no name, no number, no address; the item and the answer to "who is asked" carry the same two values. The supplier list, with its names, stays the Supplier screen's, and is refused to a person who has only the item permissions.

**A list that a client leaves out of a form is left as it is.** `aliases`, `customerCodes`, `supplierIds` on units, manufacturers and items, and `manufacturerIds` and `itemCategoryIds` on suppliers, are the whole lists when sent (a row left out is removed; an empty list takes everything away) and are not touched when left out (null). A browser tab that still runs an older version of the application cannot wipe what it does not know.

**A row of a customer or a supplier the person may not see is neither shown nor removed by their save.** An item's links to such rows stay as they are.

**The suppliers named for an item are one list, written from either window.** The Item window's Suppliers box and the Supplier window's Items table (`SupplierInput.ItemIds`, answered as `itemIds` and `items`) are the same `item_suppliers` rows. Naming a supplier for an item from the supplier's side changes the item, so it takes the right to change items (`procurement.basic.items.item.edit`; a save that leaves the list as it is asks for nothing), an item that is new on the list must exist and be switched on (`supplier.item_unavailable`), and an item the supplier already has may stay after it is switched off. A deleted item is not shown, is not touched by the supplier's save, and is named again when it is brought back. Each item whose list changes says so in its own log, by supplier IDs only, and moves its version, so an Item window that was open before is refused rather than undoing the change; the supplier's own log says it once, by item IDs. Items are many, so the Supplier window finds one by searching (`GET /procurement/items/options`) and adds it; it does not hold them all.

## Consequences

An item can be created before any supplier, customer, category, unit or manufacturer is known to it; the RFQ will say what it needs. Deleting a unit, category or manufacturer that an item or a supplier uses is refused ("make it inactive instead"), as it is for the lists of Operations.

The next stages build on this: the RFQ finds items by a customer's number, then by manufacturer and part number, creates the missing masters in its own save, and offers to send to exactly the suppliers `SupplierResolution` finds.
