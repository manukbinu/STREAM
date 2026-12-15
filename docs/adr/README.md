# Architecture decision records

One short file per decision that would be expensive to reverse. Status is *Accepted* once the client or the plan has agreed it. "Built in" says
which stage implements it; a decision can be accepted before it is built.

| # | Decision | Built in |
|---|---|---|
| [0001](0001-service-boundaries.md) | Four processes: gateway, Identity, Administration, Audit | Stage 1 (skeleton) |
| [0002](0002-clean-architecture-and-handlers.md) | Clean Architecture; handlers without a mediator library | Stage 1 |
| [0003](0003-database-topology.md) | Two databases, schema per service, least-privilege roles | Stage 2 |
| [0004](0004-audit-columns-and-soft-delete.md) | Eight audit columns on every table; soft delete | Stage 2 |
| [0005](0005-transactional-outbox.md) | Transactional outbox instead of a message broker | Stage 2 |
| [0006](0006-authorization-model.md) | Cascading permissions, one evaluator, change feed | Stages 3 and 6 |
| [0007](0007-internal-endpoints.md) | Internal endpoints on loopback ports with API keys | Stage 1 |
| [0008](0008-package-and-version-management.md) | Central package management and version pinning | Stage 1 |
| [0009](0009-frontend-design-system.md) | Own design system; shared components only | Stage 1 (rules), Stage 2 on |
| [0010](0010-api-conventions.md) | URL versioning, one error contract, OpenAPI per version | Stage 1 |
| [0011](0011-ids-from-a-per-schema-hilo-sequence.md) | Ids from a per-schema HiLo sequence (refines 0004) | Stage 2 |
| [0012](0012-activity-events-are-raw-json-judged-one-by-one.md) | Activity events travel as raw JSON; the receiver judges each (refines 0005) | Stage 2 |
| [0013](0013-design-tokens-and-the-theme-engine.md) | Design tokens, the theme engine and the brand colour guarantee (builds on 0009) | Stage 2 |
| [0014](0014-neumorphic-glass-visual-identity.md) | One visual identity: glass layers, neumorphic controls (builds on 0009, 0013) | Stage 2 addendum |
| [0015](0015-modal-first-record-forms.md) | Records are created, edited and viewed in the shared modal; no form pages | Stage 2 addendum (core), Stages 4 and 5 |
| [0016](0016-working-context.md) | The working context: company, branch and financial period on every request and transactional table (refines 0003, 0004) | Stages 3B, 5 and 5B |
| [0017](0017-financial-years-and-periods.md) | Financial years and periods: one calendar per company, one life cycle | Stage 5B |
| [0018](0018-access-tokens-and-signing-keys.md) | Access tokens: ES256, `at+jwt`, two claims, ten minutes; one signer, published keys (refines 0006) | Stage 3 |
| [0019](0019-sessions-refresh-tokens-and-sign-in.md) | Sessions, rotating refresh tokens with theft detection, the cookie, lockout, the password gate | Stage 3 |
| [0020](0020-the-permission-catalog-and-the-evaluator-as-built.md) | The permission catalog as manifests and the evaluator as built (refines 0006) | Stage 3 (screens in Stage 6) |
| [0021](0021-propagating-permission-changes.md) | Snapshot, change feed with a cursor that cannot skip, fail-closed, deny by default (refines 0006) | Stage 3 |
| [0022](0022-the-working-context-foundation-as-built.md) | The working-context foundation as built: branch access, the period table, the share lock, named activities (refines 0016) | Stage 3B |
| [0023](0023-the-angular-session.md) | The Angular session: token in memory, refresh on use and one at a time, every tab in step (builds on 0018, 0019) | Stage 4 |
| [0024](0024-the-menu-preferences-and-appearance.md) | The server-built menu, a person's own preferences, the appearance sync and the text size (refines 0006, 0013) | Stage 4 |
| [0025](0025-keeping-the-first-load-small.md) | Keeping the first load small: icon data, a tokens entry point, lazy pages (refines 0009) | Stage 4 |
| [0026](0026-where-a-person-may-work.md) | Where a person may work: the scope in the snapshot, the context check on every request, the working-context API (refines 0016) | Stage 5 |
| [0027](0027-identitys-copy-of-companies-and-branches.md) | Identity's copy of companies and branches: events through the outbox, newest change wins, creators are given access | Stage 5 |
| [0028](0028-records-open-in-the-modal-from-the-address.md) | Records open in the modal from the address: one definition per record, the list in the address (refines 0015) | Stage 5 |
| [0029](0029-people-roles-and-access-as-built.md) | People, roles and access as built: safeguards, one version for a person, what an administrator may give | Stage 5 |
| [0030](0030-companies-branches-and-the-working-context-as-built.md) | Companies, branches and the working context as built: who sees what, a branch without a foreign key, one remembered choice per person and company | Stage 5 |
| [0031](0031-financial-years-and-periods-as-built.md) | Financial years and periods as built: what a wrong move answers, what is locked while it runs, what can be chosen in the header (refines 0017) | Stage 5B |
| [0032](0032-permission-management-as-built.md) | Permission management as built: what an administrator may give, what keeps somebody able to administer, an effective view that is the enforced one | Stage 6 |
| [0033](0033-activity-log-queries-and-delivery-as-built.md) | The activity log as built: who may read what, paging that cannot skip an entry, a delivery status that says when a source is behind | Stage 7 |
| [0034](0034-personalization-as-built.md) | Personalization as built: the server owns the settings, a colour that cannot be read is never painted, an uploaded picture is judged by its bytes | Stage 8 |
| [0035](0035-the-gateway-serves-the-application.md) | The gateway serves the application: one origin, a policy that allows scripts only from itself, files that are never stale | Stage 9 |
| [0036](0036-a-company-starts-with-its-current-financial-year.md) | A company starts with its current financial year and period: made in the same save as the company, Open, with the current month Open; the seed gives it to companies that have none | Stage 9 follow-up |
| [0037](0037-a-new-installation-starts-with-the-saved-look.md) | A new installation starts with the organization's saved look: a seed file written from a running system, applied only where the organization has no look | Follow-up |
| [0038](0038-the-sign-in-page-has-a-product-side-and-an-organization-side.md) | The sign-in page: a fixed product side beside the side the organization makes its own; pictures up to 5 MB; light by default | Follow-up |
| [0039](0039-a-forgotten-password-is-reset-by-an-emailed-link.md) | A forgotten password is reset by a link sent to the person's email: single use, short-lived, sent over any SMTP server | Follow-up |
| [0040](0040-mail-is-configured-in-the-application.md) | Email is configured in the application: SMTP or Microsoft 365, secrets encrypted, an editable reset message | Follow-up |
| [0041](0041-operations-lives-in-the-administration-service.md) | Operations lives in the Administration service for now; each of its lists may be shared by all branches or kept branch-wise | Follow-up |
| [0042](0042-suppliers-and-their-bank-accounts.md) | Suppliers have their own tables and several bank accounts, one the default; every bank change is in the log; parts of the window are shared with customers | Follow-up |
| [0043](0043-procurement-masters-belong-to-the-company.md) | Procurement's items, categories, manufacturers and units belong to the company; other names are rows; one rule says which suppliers an item is asked of; a supplier is shown by its ID only | Follow-up |
| [0044](0044-the-rfq-is-a-branch-record-with-the-companys-own-number.md) | The RFQ is a branch record, not tied to a financial period, with the company's own number taken under a lock; lines and files are logged through it; a line can make its item in the same save; a supplier is shown by its ID only | Follow-up |
| [0045](0045-a-customers-rfq-files-are-read-by-layout-into-a-draft-rfq.md) | A customer's PDF and Excel files are read by their layout (not their owner) into a draft RFQ: one neutral form, readers as plain rules, two files merged, units and items matched and never guessed, what to check said | Follow-up |
| [0046](0046-approval-is-by-role-and-the-role-reaches-the-services-in-the-security-snapshot.md) | An RFQ is approved by the members of a role the company chooses; the person's role ids travel in the security snapshot; Approve and Return need the role, two decisions at once give one success | Follow-up |
| [0047](0047-notifications-are-addressed-to-a-person-or-a-role-and-resolved-when-answered.md) | Notifications are addressed to a person or a role and resolved when read, not copied per person; a request is answered once and leaves every list | Follow-up |
| [0048](0048-mail-is-sent-as-the-signed-in-person-with-their-own-mail-account.md) | Each person has their own mail account (address, mailbox password or a proved address) and what they send themselves goes out from it; other services send as a person through one internal endpoint with a request id that makes a repeat harmless | Follow-up |
| [0049](0049-an-rfq-is-sent-to-its-suppliers-as-one-enquiry-each-by-id-only.md) | An approved RFQ is sent to its suppliers from the RFQ window as one enquiry each, by supplier ID only: Excel and PDF sheets with nothing about the customer, one send per supplier as the signed-in person, outcome kept | Follow-up |
| [0050](0050-lists-and-documents-are-printed-and-exported-from-the-lists-own-query.md) | The new lists and an open RFQ are printed and exported as Excel and PDF from the list's own query (same filter, search, sort and reach), refused above a row limit rather than cut, one model and two writers, print as a PDF in a new tab | Follow-up |
| [0051](0051-an-ai-reader-reads-files-no-built-in-reader-knows-and-nothing-is-relied-on-unchecked.md) | An AI reader reads only files no built-in reader knows, and only where a key is configured: off the request by a worker with a lease, the RFQ made by the person who asked, every identifier looked up in the file's own text, always marked to be checked | Follow-up |
| [0052](0052-the-application-may-show-a-blob-pdf-so-that-a-printed-list-can-be-read-and-printed.md) | The application's content security policy says `object-src blob:` instead of `'none'`, so that a printed list (a PDF the page made and opened in a new tab) is shown by the browser's PDF viewer; nothing else about the policy changes | Follow-up |
| [0053](0053-an-import-makes-the-items-its-file-names-in-the-item-window-one-after-another.md) | The items a customer's file names that the company lacks are made in the Item window, one after another, started with what the file said, and named on the RFQ's lines in one save; a feature asks for another feature's window through a token in `core` that the application's root answers | Follow-up |
| [0054](0054-a-person-may-send-through-a-mail-server-of-their-own-and-finds-their-mail-in-operations-too.md) | A person may name a mail server of their own (its name, port and security, and their mailbox's user name and password there) and so send whatever the organization does; a saved password is kept only while mail goes to the same place; the server connects only to mail servers on the public internet, on the ports mail is submitted on, over a secure connection, judged again just before connecting. The page is also Operations > Settings > Mail Configuration, the same page as Settings > Mail |
| [0055](0055-product-groups-are-one-list-of-three-levels-and-a-customers-list-of-them-is-loaded-from-an-excel-file-by-number.md) | A product group is one record of one table whatever its kind (main group, sub group, product group), a company entity under Procurement > Basic with a number that is one per company; what it is never changes, where it sits can; a customer's list of them is loaded from an Excel file by number (checked first, then saved all or nothing, adding and changing, never deleting) |

| [0056](0056-an-item-is-listed-under-a-main-group-and-a-sub-group-and-the-third-level-is-the-items.md) | An item is listed under a main group or a sub group of the product groups and a supplier is linked to the ones it deals in; the third level of the product groups is the list of the items themselves, so nothing is tied to it; item categories are gone; an enquiry looks at the item's own suppliers, then its manufacturer's, its sub group's, its main group's |

| [0057](0057-a-manufacturer-has-an-id-and-what-a-supplier-is-approved-for-is-kept-for-each-item.md) | A manufacturer may have an ID (the number a customer's list gives it), and two share a name only when both have one; manufacturers are named "ID · name"; the dropdowns of manufacturers and supplier IDs search the server, at most 50; what a supplier is approved for (a manufacturer it deals in, or local manufacture) is kept for each item, changed from the item's window, and goes with the supplier or the manufacturer when either is taken away |
| [0058](0058-an-approved-vendor-list-is-loaded-from-excel-by-number-and-only-adds.md) | A customer's approved vendor list is loaded from an Excel file on the Supplier page, found by number: it adds suppliers (the vendor number is the supplier ID), manufacturers, items and what each supplier is approved for, never changes or deletes what exists, checks first and saves all or nothing, leaves out the vendors it is told to |

New decisions get the next number. Do not edit an accepted record to change its decision; write a new one that supersedes it.
