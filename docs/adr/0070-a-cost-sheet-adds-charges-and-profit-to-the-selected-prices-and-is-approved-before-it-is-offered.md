# 0070. A cost sheet adds charges and profit to the selected prices, and is approved before it is offered

Status: Accepted (2026-12-23). Followed by [`0071`](0071-a-proposal-offers-the-approved-prices-to-the-customer-and-goes-through-revisions-until-it-is-finalised.md): a cost sheet gets its later versions, with the unit price of the version before beside the new one, from the revisions of the proposal that is made of it; it cannot be taken back once the customer has its prices, and is locked when the proposal ends. Asked for by the client: "there is a process called cost sheet preparation in our company: after the price comparison we add our profit margin and some other changes like shipping, handling and other charges, so I have to prepare another menu named cost sheet after price comparison". The second of three steps from the suppliers' prices to the customer's answer; the proposal to the customer follows and has a record of its own. Builds on 0069 (the price comparison), 0046 (approval by a role) and 0047 (notifications).

## Decision

**One cost sheet for an RFQ** (`cost_sheets`, Operations > Activity > Cost Sheet, `/api/v1/operations/cost-sheets`). It is a branch record like the RFQ and the comparison, with no financial period and no `BranchReach`, in the RFQ's own branch; its number is the company's own (`CS-26-00001`). It is made for an RFQ whose price comparison is completed, from its own menu or with *Prepare cost sheet* on the comparison. It has versions, 0 the original, with the numbers of the comparison's; for now there is only the original.

**Four states.** `Draft`, `Submitted`, then `Approved`, or `Returned` with a reason. While it can be changed (Draft and Returned) it holds only what people set: the charges, the profit percentages, the exchange rates and the remarks. **Its costs are never copied into it**: they are read from the comparison each time it is looked at. *Submit* writes every item down with what it is offered at (`cost_sheet_lines`) and beside each charge what it came to, and from then on nothing changes it. *Change again* makes a submitted or approved one a draft: what was kept goes, what was set stays, and it needs approval again. It changes neither the RFQ, nor a quotation, nor what the comparison says.

**Every figure is worked out in one pure place**, `Costing`. The window, the list, the printed page and the submitting all ask it, and the window calculates nothing: it shows what `POST .../preview` answers. The example the client was shown is its first test, with 243.00 of shipping for the whole RFQ and 10% profit:

| | Cost | Charges | Profit | Amount | Unit price |
|---|---:|---:|---:|---:|---:|
| Spiral gasket, 10 EA | 130.00 | 13.00 | 14.30 | 157.30 | 15.73 |
| Ball valve 2", 2 EA | 2,200.00 | 220.00 | 242.00 | 2,662.00 | 1,331.00 |
| Stud bolt M16, 50 EA | 100.00 | 10.00 | 11.00 | 121.00 | 2.42 |
| **Total USD** | **2,430.00** | **243.00** | **267.30** | **2,940.30** | |

1. **Cost** is what the selected supplier's price comes to in the comparison's currency, which is the cost sheet's too.
2. **A charge** is for the whole RFQ or for one item, and is an amount (in any currency, with a rate) or a percentage of what the suppliers' prices come to, never of other charges. One for the whole RFQ is shared over the items that are offered by what they cost, or equally when none costs anything. It is shared in whole cents and what is left over goes to the items that cost most, so the shares of a charge always add up to it.
3. **Profit** is a percentage of cost and charges together: one for the sheet, and an item can have its own. Neither it nor a charge can be below 0. An empty field is not taken for 0: a sheet without a profit percentage has no prices and cannot be submitted.
4. **The unit price** has the decimals of its currency, and four when it is below 1, so that 0.0135 is not sold as 0.01. The amount is the unit price times the quantity, and **the profit that is shown is what is left after cost and charges**, so every row and every total adds up (the database checks it too). It can be a little off the percentage. Rounding never eats into cost and charges: a unit price that would is rounded up instead.

**An item that nobody quotes stays in it** without figures, because the customer is told *Not quoted*; one the comparison leaves out is not in it. What is set for an item that has no supplier is kept and not counted, and that is pointed out.

**The kinds of charges** are a list of the company's own (`charge_types`, Operations > Basic > Charge Type). A company starts with Shipping, Handling, Customs duty, Insurance, Bank charges and Other: a new one is made with them in the same save, and the seed gives them to one that has none. One that a cost sheet uses cannot be deleted. One that is switched off is not offered for a new charge, and stays on a sheet that has it.

**It is approved as an RFQ is** (0046): by the members of a role the company chooses (Operations > Settings > RFQ Settings, "Who approves cost sheets"), which the sheet keeps from the moment it is submitted. **Choosing a role there gives no right**: its members also need the right to view cost sheets, or they cannot open what they are asked about, and the card says so. Submitting needs the right to edit; approving and returning need the right to view and the role, and name the version the person looked at. Whoever approves it is told of each item whose lowest price was not selected, with the reason, and of each item without a price. The request (`cost_sheet.submitted`) leaves every list when somebody decides or takes the sheet back, and whoever submitted it is told (`cost_sheet.approved`, `cost_sheet.returned`). No notification holds an amount, a percentage or the reason of a return.

**Nobody submits costs they have not seen.** The window sends back a stamp of what the comparison said; if it says anything else by now the answer is 409 `cost_sheet.costs_changed` and the new costs are shown. Submitting also moves the comparison's version, so one that is taken back while it runs is seen as well.

**What it holds in place.** Once it is submitted, the comparison cannot be changed again (`price_comparison.cost_sheet_submitted`): the cost sheet is taken back first. Before that it can, and the sheet then says that its prices are being changed and cannot be submitted. A comparison with a cost sheet cannot be deleted. Both refusals name the cost sheet by its number, whoever asks, because nobody could act on them otherwise; they say nothing else of it. A cost sheet can be deleted only while it can be changed.

**Rights** are the page's own (`operations.activity.cost-sheets.cost-sheet`: view, create, edit, delete, restore, export, print), so that somebody can compare prices without seeing the profit. The windows of an RFQ's records show the way from one to the next (`RecordChain`), and name only those the person may view. **A role that holds all of Operations holds this too**: look at those roles before it goes live. Deleted records shows neither a cost nor the profit. **The activity log** says which parts and which items were changed, and who submitted, approved, returned or took it back; it holds no amount, percentage, rate, reason or remark.

**On paper.** The list is printed and exported like every other (0050). One cost sheet is an Excel file or a PDF for the company's own use: it names suppliers and shows costs and profit, so it is never sent to a customer.

## Consequences

- A draft shows other figures tomorrow than today when the comparison is changed in between. What was set for an item stays with it.
- The exchange rates of charges follow the rules of 0069: the day's when the currency first appears, then as saved until a person asks for the day's or types one.
- A second window over the first is opaque now (`docs/ui-library.md`): figures under figures could not be read through it.
- What an earlier version asked for each item will stand beside the new price when there are revisions, which come with the proposal.
- Not part of this: typing a final price directly, a discount, VAT (it belongs to the proposal), and anything the customer sees.
