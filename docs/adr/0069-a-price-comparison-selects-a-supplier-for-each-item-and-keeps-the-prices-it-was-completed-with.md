# 0069. A price comparison selects a supplier for each item of an RFQ, and keeps the prices it was completed with

Status: Accepted (2026-12-23). Followed by [`0070`](0070-a-cost-sheet-adds-charges-and-profit-to-the-selected-prices-and-is-approved-before-it-is-offered.md): once the cost sheet that is made from a comparison is submitted, the comparison cannot be changed again until that is taken back, and one with a cost sheet cannot be deleted. Its later versions, and its lock at the end, come with the proposal ([`0071`](0071-a-proposal-offers-the-approved-prices-to-the-customer-and-goes-through-revisions-until-it-is-finalised.md)). Asked for by the client: "each supplier may offer the lowest price for different items … I want to introduce a separate menu called Price Comparison. Under this menu, users should be able to select an RFQ, compare the prices quoted by all suppliers for each item, and select the supplier offering the lowest price for each individual item". The first of three steps from the suppliers' prices to the customer's answer; the cost sheet (0070) and the proposal follow and have records of their own. Builds on 0044 (the RFQ), 0067 (the supplier quotation) and 0068 (how a supplier is named).

## Decision

**One comparison for an RFQ** (`price_comparisons`, Operations > Activity > Price Comparison, `/api/v1/operations/price-comparisons`). It is a branch record like the RFQ, with no financial period and no `BranchReach`, in the RFQ's own branch; its number is the company's own (`PC-26-00001`, taken under the lock of 0044). It is made for an RFQ that is approved or sent and has a price from at least one supplier, from its own menu or with *Compare prices* on the RFQ's Suppliers tab. It has versions, 0 the original, so that a later round with the customer can be a version and not a second comparison; for now there is only the original.

**Two states.** A `Draft` holds only what people decide: the currency, the rates, the quantity and unit of each item, and what becomes of it. **The prices are never copied into a draft**: they are read from the quotations each time it is looked at, so an answer that comes in shows at once. *Complete* writes down every supplier's offer as it stands (`price_comparison_offers`), and from then on nothing that happens to a quotation changes it. *Change again* makes it a draft that follows the quotations again, with what was decided still in it. It changes neither the RFQ nor a quotation.

**Every rule is in one pure place**, `PriceComparing`: which price counts, what it is in one currency, which is the lowest, which is selected, and what a person has to look at. The window, the list, the printed page and the completing all ask it, and the window calculates nothing: it shows what `POST .../preview` answers. The example the client was shown is its first test (EUR at 1.0859):

| | SED-S003 | SED-S008 | SED-S014 |
|---|---:|---:|---:|
| Spiral gasket, 10 EA | **13.00** | 14.20 | 13.90 (EUR 12.80) |
| Ball valve 2", 2 EA | 1,180.00 | **1,100.00** | not quoted |
| Stud bolt M16, 50 EA | 2.10 | 2.35 | **2.00** |
| All they gave a price for | 2,595.00 | 2,459.50 | 239.00 |
| **Selected** | | | **USD 2,430.00** |

**Which price counts.** The supplier's latest version that has any price. An item asked for in it without a price has the last price an earlier version gave, with what was asked for that one, and that is pointed out. An item that was taken out of that version has no offer from the supplier.

**Which items are the same.** An item is found by the RFQ's line; one that only a revision asks for by the company's item, and otherwise by exactly the same description, manufacturer and part number. Never by likeness: what is not surely the same stands in a row of its own.

**The lowest** is the smallest price above 0 in the comparison's currency; of two equal ones the shorter delivery, then the supplier's ID. It is selected without anybody doing anything, and goes on following the quotations until a person selects a supplier. **A supplier whose price is higher than a comparable one needs a reason** in words, which the cost sheet's approver will read. An item can also be *Not quoted* (the customer is told that there is no price) or *Left out*. One supplier is selected for an item: its quantity is not split. Prices are compared as they were quoted: delivery days, the delivery terms the supplier was asked for, and what it says itself in its remarks (that it quotes on other terms, that packing comes on top) stand beside them and are not worked in.

**What keeps a price from being compared:** another unit than the item is compared in, no currency, no exchange rate. The window says why, and it cannot be selected. **What is pointed out and left to a person:** a price of 0, a validity that has passed, another quantity or other words than here, an earlier price, a quotation nobody has checked, a later version without prices, a price that could not be compared, an item nobody quoted, and a quotation whose supplier is still to be chosen. Completing takes one yes to all of it.

**Exchange rates** are the day's, from the source the Countries screen uses, with the day and the source named. They are saved with the draft and stay as they were saved, until a person asks for the day's rates or types one; a typed one is marked, and the server judges whether it was typed by comparing it with the saved and the day's. If the source cannot be reached, a person types them. The rates used are kept with the completed comparison. An amount is worked out from the exact price and rounded once, to the decimals its currency has, so a shown price times the quantity can differ from it by a cent.

**Nobody completes what they have not seen.** The window sends back a stamp of the figures it showed: prices, rates, quantities and everything pointed out, and nothing the person chose. If it is no longer that, the answer is 409 `price_comparison.prices_changed` and the new prices are shown. Completing also moves the version of every quotation it uses, so a price that is changed while it runs is seen as well. **A quotation that a completed comparison uses cannot be deleted**; an item or a unit of measure in any comparison cannot either.

**Rights** are the page's own (`operations.activity.price-comparisons.price-comparison`: view, create, edit, delete, restore, export, print). They are enough to see the suppliers' prices for the RFQs of the person's branch, without the right to Supplier Quotation. **The activity log** says which items were changed and which supplier IDs were selected, and holds no price, rate, reason or remark.

**On paper.** The list is printed and exported like every other (0050). One comparison is an Excel file or a PDF for the company's own use, with its rates, reasons and what was pointed out. A page holds at most 8 suppliers beside each other, so a comparison of more is refused as a PDF, in words, and is an Excel file of any width.

## Consequences

- A draft shows other figures tomorrow than today if a supplier answers in between. That is wanted; the number of items it covers can also grow, when a revision asks for something the RFQ does not have. An item that is saved stays, and is left out by a person.
- The shared table got a row under its columns and a column that stays in place, and the library a single radio button for a table's cell (`docs/ui-library.md`), because a comparison of many suppliers is wider than any screen.
- `ExchangeRates` now keeps twelve decimals, for currencies of which one unit is worth almost nothing.
- Not part of this: splitting an item between suppliers, telling suppliers that they were or were not selected, ordering from them, and anything the customer sees.
