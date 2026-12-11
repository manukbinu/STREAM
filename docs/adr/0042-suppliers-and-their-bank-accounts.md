# 0042. Suppliers have their own tables and several bank accounts, and share parts of their window with customers

Status: Accepted (2026-12-11).

## Decision

**A supplier is its own record, not a kind of customer.** It has its own tables (`suppliers` and what belongs to it), its own permissions and its own branch-wise switch, so either can change without the other. Its files are rows of `supplier_files`, so a supplier can never name a customer's file, nor the reverse.
What guards an upload (the size limits, and the type judged by the file's own bytes) exists once and both records use it.

**A supplier can have several bank accounts, and while it has any exactly one is the default.** The save keeps that rule, not a database index, so that moving the default in one save cannot trip a constraint. An account needs an account number or an IBAN. An IBAN is checked by its check digits and the length its country uses (ISO 13616) and kept without spaces;
it may be left empty, because not every country has IBANs.

**Bank details are written to the activity log in full, as they were and as they are.** They are deliberately not marked `[SensitiveData]`, which would leave them out of the log: a wrong or dishonest change to where money is paid must be traceable. A new supplier's accounts get an entry of their own. Everyone who may open a supplier sees them; a permission of their own can be added if that is not wanted.

**The supplier ID is proposed, not assigned.** The window fills in the next number in the pattern of the newest ID that ends in digits (SED-S012 gives SED-S013), counting every branch and deleted suppliers, and the person may type over it. The save still refuses an ID that is taken.

**The same TRN or trade licence number is a warning, never a refusal,** because the companies of one tax group share a TRN.

## Consequences

The points of contact, the documents, the picture and the terms table of the customer and supplier windows are one set of components (`features/operations/record-parts`), so a change to one changes both.

A form with tabs now shows the tab that holds the first mistake when Save finds it, whether the form or the server found it. The library does this (`erp-tabs`), so every form with tabs has it.
