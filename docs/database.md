# Database

How the data is stored, who may touch it, and how a change in a service ends up in the activity log. Decisions and their reasons are in
[`adr/0003`](adr/0003-database-topology.md), [`0004`](adr/0004-audit-columns-and-soft-delete.md), [`0005`](adr/0005-transactional-outbox.md),
[`0011`](adr/0011-ids-from-a-per-schema-hilo-sequence.md) and [`0012`](adr/0012-activity-events-are-raw-json-judged-one-by-one.md).

## Topology

| Database | Schema | Used by | Application role | Owner role (migrations only) |
|---|---|---|---|---|
| `mainDB` | `identity` | Identity | `erp_identity_app` | `erp_main_owner` |
| `mainDB` | `administration` | Administration | `erp_administration_app` | `erp_main_owner` |
| `activitylog` | `activity` | Audit | `erp_activity_app` | `erp_activity_owner` |

`mainDB` is created quoted, so the capital letter is real. The automated tests use `mainDB_test` and `activitylog_test`, never the development data.

None of the five roles is a superuser. Each application role can use only its own schema, and no foreign key or grant crosses a service boundary, so a schema can move
to its own database later by changing a connection string.

| Role | May | May not |
|---|---|---|
| `erp_identity_app`, `erp_administration_app` | Read and write the tables of its own schema; use that schema's sequences | Change the structure of anything; see the other service's schema; read `__ef_migrations_history` |
| `erp_activity_app` | `INSERT` and `SELECT` on `activity.activity_logs` | `UPDATE`, `DELETE`, `TRUNCATE`; read `__ef_migrations_history` |
| `erp_main_owner`, `erp_activity_owner` | Create and change tables (the migrator only) | `UPDATE` or `DELETE` activity rows: the append-only trigger refuses it for the owner too |

## Set up and migrate (local)

PostgreSQL 17 from Homebrew runs as a service. Local connections are trusted, so the passwords below are not checked locally, but the roles' grants still apply.

```bash
brew services start postgresql@17
scripts/db/setup-local.sh      # roles, databases, schemas, grants (also *_test); new random passwords and internal key into user-secrets
scripts/db/migrate.sh          # EF Core migrations and the idempotent seed, for mainDB, activitylog and the *_test databases (in mainDB a company that has no financial year is given the current one, docs/adr/0036, and an organization with no look of its own gets the saved one, docs/adr/0037; the test databases are not seeded with either)
```

Both scripts are safe to repeat. `setup-local.sh` rotates the passwords and the internal API key, so restart the services after running it again. Nothing is ever dropped.
Services never migrate themselves: the `DbMigrator` tool does, with the owner credentials, so an application role never needs the right to change a schema.

## What exists after Stage 2

| Table | Holds |
|---|---|
| `identity.users` | Users. The system user (`id` 1, `system`, cannot sign in) is seeded; Stage 3 added the credential and lockout columns (below) |
| `identity.outbox_messages`, `administration.outbox_messages` | Events waiting to be delivered to the Audit service |
| `activity.activity_logs` | The activity log (written only by the Audit service) |
| `<schema>.__ef_migrations_history` | EF Core's own record of applied migrations |

## What Stage 3 added to the `identity` schema

| Table | Holds |
|---|---|
| `users` (extended) | Normalised username and email (unique, case-insensitive), password hash (never logged or audited), must-change flag, failed-login count, lockout end, last sign-in |
| `user_sessions` | One per sign-in: persistent or not, address and browser, last seen, expiry, when and why it ended |
| `refresh_tokens` | Only the SHA-256 of each token, its session, the token it replaced (`parent_id`), expiry, when spent |
| `roles`, `user_roles` | Roles (the protected `system-administrator`) and who holds them |
| `permission_nodes`, `permission_actions`, `permission_entries` | The catalog: the module, section, menu and page tree, the verbs, and which verbs exist on which page. Synchronised from the manifests by the migrator |
| `role_grants`, `user_permission_rules` | What a role grants at a node for one verb or all; what a person is directly granted or denied (the evaluator's inputs) |
| `authz_changes` | The change feed: which user or role changed, stamped by PostgreSQL with the id of the transaction that wrote it (`pg_current_xact_id()`). Purged after a day |

The housekeeping that keeps `authz_changes`, spent `refresh_tokens` and ended `user_sessions` from growing for ever runs hourly inside Identity (physical deletes of operational rows; the activity log is the durable record of who signed in and out). A migration backfills the normalised username of existing rows.

## What Stage 4 added

| Table | Holds |
|---|---|
| `identity.permission_nodes` (extended) | `is_personal`: the page is open to every signed-in user, so it needs no grant to appear in the menu (the personal Settings pages). Icon, route and order were already columns; the migrator now rewrites them on existing rows, so a manifest change reaches the database |
| `administration.user_preferences` | One row per person with their explicit appearance choices as a JSON object (`settings`, `jsonb`, checked to be an object). `user_id` is a logical reference to `identity.users` (no foreign key across schemas) with a partial unique index among live rows. Saving the same set again writes nothing; resetting soft-deletes the row, and a later save adds a new one |

## What Stage 5 added

| Table | Holds |
|---|---|
| `administration.companies` | The legal entities: code (unique among live rows, case-insensitive), name, legal name, registration and tax numbers, contact details, address, country and time zone, `is_active`. Global master data, so it carries no company column |
| `administration.branches` | The branches of a company: `company_id`, code (unique within the company among live rows), name, contact details, address, `is_active`. Company-scoped (it derives from `CompanyEntity`); `company_id` is stamped by the platform when the row is inserted and has no foreign key on purpose: with one, EF Core would fill the not-yet-stamped key from a sequence. Which company a branch may belong to is decided by the context middleware (the person works in it) and the write guard, and the company filter keeps every read inside it ([`adr/0016`](adr/0016-working-context.md)) |
| `administration.user_working_contexts` | One row per person and company: the branch they last worked in there, and (from Stage 5B) the year and period. Logical reference to `identity.users`; never company-filtered, because it is read across companies to find where the person worked last |
| `identity.org_companies`, `identity.org_branches` | Identity's copy of the companies and branches that exist, kept by the events Administration sends ([`adr/0027`](adr/0027-identitys-copy-of-companies-and-branches.md)): id, code, name, `is_active`, whether the source was deleted, and when the source last changed (the newest change wins, so a late or repeated event does no harm) |
| `identity.user_org_access` | Where a person may work: a company, and either every branch of it (`branch_id` empty, including branches added later) or one chosen branch. Real foreign keys to the copies above |
| `identity.users` (extended) | `has_all_companies_access` (the first administrator: every company, present and future; the application cannot give it to anyone), `default_company_id` and `default_branch_id` (where a person starts when nothing is remembered) |

A company or branch that Administration changes reaches Identity through the outbox, in the same transaction as the change (`destination = identity`); Identity applies it at `POST /internal/v1/org-events`, and `POST /internal/v1/org/republish` on Administration sends everything again if the copy ever has to be rebuilt. The person's scope (companies, branches, all-companies) is part of the security snapshot every service reads, so a change of access reaches the other services in about two seconds like any other change of rights.

## What Stage 5B added

| Table | Holds |
|---|---|
| `administration.financial_years` | A company's years: code, name, `start_date` and `end_date` (calendar dates, `date`), `status` (`Draft`, `Open`, `Closed`, `Locked`, stored as text and checked), `is_active`, and who changed the status last and when (`status_changed_at`, `status_changed_by`, and the name as it was, `status_changed_by_name`, because Administration cannot read user names). Company data (`CompanyEntity`); code unique per company among live rows; `end_date > start_date`; no two live years of one company overlap |
| `administration.financial_periods` | A year's periods: the same, plus `financial_year_id` (composite foreign key `(financial_year_id, company_id)`, so a period can never sit in another company's year) and `sequence_number` (unique per year among live rows); `end_date >= start_date`; no two live periods of one company overlap |
| `administration.user_working_contexts` (extended) | `last_financial_period_id` now has its real composite foreign key `(last_financial_period_id, working_company_id)` |

Overlap is refused twice, once by the handler (a message on the date field) and once by PostgreSQL: the migration installs the trusted extension `btree_gist` and adds two exclusion constraints, `ex_financial_years_no_overlap` and `ex_financial_periods_no_overlap` (`EXCLUDE USING gist (company_id WITH =, daterange(start_date, end_date, '[]') WITH &&) WHERE (is_deleted = false)`), so two administrators saving at the same moment cannot both succeed; the loser gets the same answer. Year commands lock the year row (`FOR NO KEY UPDATE`) and period commands share-lock it inside their transaction, so a close and a write cannot pass each other. Like branches, the two tables have no foreign key to `companies` ([`adr/0030`](adr/0030-companies-branches-and-the-working-context-as-built.md)). The posting guard of Stage 3B reads these rows (`IFinancialPeriodRecord`) when a transaction is posted.

## What Stage 7 added

| Table | Holds |
|---|---|
| `activity.source_statuses` | The latest backlog each service reported (one row per service): events waiting, events parked, the age of the oldest, when it last delivered, and when Audit heard from it. Written through the one grant the application role has beyond INSERT and SELECT; the log itself stays insert-only |
| `activity.activity_logs` (guarded further) | A trigger now refuses TRUNCATE as well as UPDATE and DELETE, for everyone including the owner role |

A company's own entries carry its id as their company and a branch's its own as their branch, so the scope rule of the log ([`adr/0033`](adr/0033-activity-log-queries-and-delivery-as-built.md)) lets only the people who have them read about them.

## What Stage 8 added

| Table | Holds |
|---|---|
| `administration.appearance_policies` | What the organization says about each setting: an optional default value and whether it is locked (a lock on `typography.scale` or `appearance.effects` is refused: they are how some people can read the screen). One row per key it says something about; saving replaces the whole set under an advisory lock, and each save is logged with old and new values |
| `administration.themes` | Named looks: the colours, mode, depth and effects of a person's own theme (twenty at most, a name unique per owner) or of an organization theme everybody may apply. Applying one copies its values into the person's own settings |
| `administration.login_page_settings` | The sign-in page's headline, message, colours and the two pictures (one row for the organization) |
| `administration.media_assets` | The pictures that were uploaded: the name it had (display only), the type found by reading the bytes, size, checksum, width and height, purpose, and where the file is. The file itself is in `Media:StoragePath` under a random name, outside any web root, exactly as uploaded |
| `administration.customers` | The customers of Operations, branch-scoped: ID (unique in the company), name, status and why it is off, TRN, country and emirate, payment schedule, contact details and address, and which file is the picture |
| `administration.customer_contacts`, `customer_terms`, `customer_documents`, `customer_files` | What belongs to a customer: its points of contact, the terms that apply to it, its documents (type, expiry, remarks) and the uploaded files (name, type found by reading the bytes, size, checksum, random name on disk) |
| `administration.suppliers` | The suppliers of Operations, branch-scoped: ID (unique in the company), name, status and why it is off, the date it is active from, TRN, trade licence number, country and emirate, payment schedule, contact details and address, and which file is the picture ([`adr/0042`](adr/0042-suppliers-and-their-bank-accounts.md)). Its category (`supplier_category_id`, a foreign key to `supplier_categories`; a manufacturer is a supplier of the Manufacturer category, [`adr/0063`](adr/0063-a-manufacturer-is-a-supplier-of-the-manufacturer-category.md)) and its name as `normalized_name` (the name written as `ProcurementText.Normalize` writes it, so that a manufacturer is found by it) |
| `administration.supplier_categories` | The kinds of supplier a company deals with, company-scoped (no branch): a code (up to 20 letters, digits, hyphens or underscores) and a name, each unique among live rows, remarks, and whether it is switched on. A company starts with five (`MANUFACTURER`, `EXCLUSIVE`, `STOCKIST`, `DISTRIBUTOR`, `LOCAL`), made with the company; the `MANUFACTURER` one cannot be deleted, deactivated or given another code, because the manufacturers are the suppliers in it ([`adr/0063`](adr/0063-a-manufacturer-is-a-supplier-of-the-manufacturer-category.md)) |
| `administration.supplier_bank_accounts` | The accounts a supplier is paid on: account name and number, IBAN (without spaces), bank and its branch, SWIFT code, currency, country and emirate, bank address, and which one is the default. An account has a number or an IBAN, which a check constraint insists on |
| `administration.supplier_contacts`, `supplier_terms`, `supplier_documents`, `supplier_files` | The same four things for a supplier as for a customer |
| `administration.payment_schedules`, `terms_and_conditions`, `document_types` | The lists a customer or a supplier picks from, branch-scoped |
| `administration.operations_settings` | Which Operations lists a company keeps branch-wise (one row per company) ([`adr/0041`](adr/0041-operations-lives-in-the-administration-service.md)), and the vendor numbers its approved vendor list import leaves out (`vendors_left_out`, [`adr/0058`](adr/0058-an-approved-vendor-list-is-loaded-from-excel-by-number-and-only-adds.md)) |
| `administration.emirates` | The seven emirates (seeded) |
| `administration.units_of_measure` | The list an item picks its unit from, company-scoped (no branch): a unit's code and name, whether it is switched on. A manufacturer is no longer a list of its own: it is a row of `suppliers` whose category is Manufacturer ([`adr/0063`](adr/0063-a-manufacturer-is-a-supplier-of-the-manufacturer-category.md)) |
| `administration.product_certificates`, `product_certificate_groups` | The certificates a line of an RFQ can ask a supplier for, company-scoped: code and name (each one of the company's among live ones), description, the company's own remarks (never sent to a supplier) and status; and the main groups and sub groups each is for (`product_group_id`, a foreign key to `(id, company_id)` of `product_groups`, restrict). One that names none is for every product ([`adr/0065`](adr/0065-a-product-certificate-is-picked-on-an-rfq-line-and-the-supplier-is-told-its-code-name-and-description.md)) |
| `administration.product_groups` | The main groups, sub groups and product groups a customer sorts what it buys into, one list, company-scoped (no branch): `level` (`Main`, `Sub`, `Product`, fixed once made), the number (unique in the company among live groups, whatever the level) and the description, the group it sits under (`parent_id`, none for a main group; a foreign key to `(id, company_id)` of the same table, restrict, and a check that only a main group has none) and status ([`adr/0055`](adr/0055-product-groups-are-one-list-of-three-levels-and-a-customers-list-of-them-is-loaded-from-an-excel-file-by-number.md)) |
| `administration.unit_aliases`, `manufacturer_aliases` | The other names a unit or a manufacturer (a supplier of the Manufacturer category: `manufacturer_id` is a foreign key to `suppliers (id, company_id)`) goes by, so a customer's document finds it. A name is held once by its entry; that no two entries share one is judged by the handlers over live entries |
| `administration.items` | The items of Procurement, company-scoped: item ID (unique in the company among live items), name, specification, the group it is listed under (`product_group_id`: a sub group, or a main group; a foreign key to `(id, company_id)` of `product_groups`, restrict; [`adr/0056`](adr/0056-an-item-is-listed-under-a-main-group-and-a-sub-group-and-the-third-level-is-the-items.md)), unit and status (its manufacturers, each with the numbers it knows the item by, are rows of `item_manufacturers`: an item has several, [`adr/0060`](adr/0060-an-item-has-several-manufacturers-and-the-vendor-list-fills-them-and-the-groups-its-suppliers-deal-in.md), [`adr/0061`](adr/0061-each-manufacturer-of-an-item-has-its-own-numbers-entered-as-a-table-of-lines.md)) |
| `administration.item_manufacturers` | The manufacturers an item may come from: one row for an item and a manufacturer (a supplier of the Manufacturer category; unique among live rows; both references are foreign keys to `(id, company_id)`, restrict), with seven numbers (`part_number`, `model_number`, `serial_number`, `drawing_number`, `position_number`, `tag_number`, `assembly_number`: up to 100 characters each, null when the manufacturer has none): the numbers that manufacturer knows the item by. Written from the Item window's Manufacturer part numbers tab and, without a number, by the approved vendor list import; what the old single `items.manufacturer_id` held was copied here when that column went ([`adr/0060`](adr/0060-an-item-has-several-manufacturers-and-the-vendor-list-fills-them-and-the-groups-its-suppliers-deal-in.md)), and the item's one `manufacturer_part_number` went to its manufacturer when the item had exactly one ([`adr/0061`](adr/0061-each-manufacturer-of-an-item-has-its-own-numbers-entered-as-a-table-of-lines.md)) |
| `administration.item_customer_codes`, `item_suppliers` | What belongs to an item: the numbers customers call it by (a customer's number names one live item) and the suppliers named for it (written from the Item window's Suppliers box or from the Supplier window's Items table: the same rows) |
| `administration.item_supplier_approvals` | What a supplier named for an item is approved for there: one row for a link in `item_suppliers` and either a manufacturer (`manufacturer_id`) or none, which is local manufacture, with the remarks of the list that says so (500 characters). A manufacturer once for a link and local manufacture once (partial unique indexes over live rows); both references are foreign keys to `(id, company_id)`, restrict ([`adr/0057`](adr/0057-a-manufacturer-has-an-id-and-what-a-supplier-is-approved-for-is-kept-for-each-item.md)) |
| `administration.supplier_manufacturers`, `supplier_product_groups` | The other manufacturers a supplier deals in (a manufacturer deals in itself without a row), and the main groups and sub groups of the product groups, a supplier deals in. An enquiry looks at the manufacturers and never at the groups (`docs/adr/0075`) (the approved vendor list import fills the groups: the main group and the sub group the numbers of a vendor's items start with) |
| `administration.rfqs` | The RFQs customers sent the company, branch-scoped and not tied to a period: the company's own number (unique in the company among live RFQs), status, customer, the customer's own number and date, buyer, currency, incoterm, ship-to, and who made it by name ([`adr/0044`](adr/0044-the-rfq-is-a-branch-record-with-the-companys-own-number.md)) |
| `administration.rfq_lines`, `rfq_files` | What belongs to an RFQ: its lines (what the customer asked for, the item matched, the extra facts as `jsonb`) and the customer's PDF and Excel files (private, named at random) |
| `administration.rfq_line_certificates` | The product certificates a line of an RFQ asks its suppliers for (a line and a certificate, each a foreign key to `(id, company_id)`), rows of their own that go with their line ([`adr/0065`](adr/0065-a-product-certificate-is-picked-on-an-rfq-line-and-the-supplier-is-told-its-code-name-and-description.md)) |
| `administration.rfq_bids`, `rfq_principals`, `rfq_bid_documents` | The bid of an RFQ ([`adr/0059`](adr/0059-the-bid-of-an-rfq-is-kept-apart-from-it-open-in-every-status-and-its-principal-part-has-a-right-of-its-own.md)): the ten answers of the Technical details and Bidder ICV tabs (one live row per RFQ; a choice is the name of its enum with a check, a score is `numeric(5,2)`), the three answers of the principal's part (one live row per RFQ), and the documents of both with their files (`kind`: one of eight fixed entries, `principal`, or an additional document of one of the two tabs, `technical_additional` or `icv_additional`; `document_type_id` for a principal's and an additional document only; `rfq_id` is null until a save names the document; the file columns as `rfq_files` has them, a principal's `file_name` is only `document` and its extension). `revision` goes up with every change so that the row's `xmin`, the version a save is compared with, moves with it; none of them is audited, their changes are logged through the RFQ |
| `administration.document_sequences` | The running number of one kind of document in one company and one year, advanced under an advisory lock inside the transaction that saves the document |
| `administration.rfq_imports` | How an RFQ was made from a customer's files: the files (a `jsonb` list of ids), the reader, the status, what the reading had to say (a `jsonb` list), and whether it is still to be checked ([`adr/0045`](adr/0045-a-customers-rfq-files-are-read-by-layout-into-a-draft-rfq.md)) |
| `administration.rfq_settings` | What a company has chosen about its RFQs: the role whose members approve them (its id and the name it had; one row per company) ([`adr/0046`](adr/0046-approval-is-by-role-and-the-role-reaches-the-services-in-the-security-snapshot.md)), the roles that are told when a supplier's quotation arrives (`quotation_roles`, a `jsonb` list of ids and names; [`adr/0066`](adr/0066-one-mailbox-sends-to-suppliers-and-is-read-for-what-they-answer.md)), and the role whose members approve cost sheets ([`adr/0070`](adr/0070-a-cost-sheet-adds-charges-and-profit-to-the-selected-prices-and-is-approved-before-it-is-offered.md)), and what a proposal starts with: the VAT (null for no VAT line), the subject and the message of its mail ([`adr/0071`](adr/0071-a-proposal-offers-the-approved-prices-to-the-customer-and-goes-through-revisions-until-it-is-finalised.md)) |
| `administration.notifications`, `notification_reads` | What people are told: addressed to one person, to one or more roles (`role_ids`, an array) or to both ([`adr/0074`](adr/0074-whoever-made-an-rfq-is-told-when-a-supplier-quotation-arrives.md)), about a company and branch and a record, resolved when a request is answered; and which person read which. Not a company's data: no company filter, the reading is the filter ([`adr/0047`](adr/0047-notifications-are-addressed-to-a-person-or-a-role-and-resolved-when-answered.md)) |
| `administration.rfq_enquiries`, `rfq_enquiry_lines`, `rfq_enquiry_files` | The enquiries of an approved RFQ to its suppliers: one for each supplier (by id only: the supplier's name and address are never kept here), the lines it is asked about, its own subject and message if it has any, where it stands (not sent, sending, sent, failed), whether it came back (`delivery_failed_at`; `returned_at` is when the last notice that was dealt with came, `resends` how often it was sent anew after one) and the exact sheets that were sent (private, named at random). Logged through the RFQ ([`adr/0049`](adr/0049-an-rfq-is-sent-to-its-suppliers-as-one-enquiry-each-by-id-only.md)) |
| `administration.supplier_quotations` | What one supplier answered to one RFQ, branch-scoped (the RFQ's branch) and not tied to a period: the company's own number (`SQ-26-00001`), the RFQ, the supplier (null only while it is still to be chosen: a check ties the two), status, whether a mail or a person made it, its latest version, when the last answer came, who looked at it. One live quotation for a supplier and an RFQ ([`adr/0067`](adr/0067-a-supplier-quotation-holds-what-one-supplier-answered-to-one-rfq-version-by-version.md)) |
| `administration.supplier_quotation_revisions`, `supplier_quotation_lines` | Its versions, 0 for the original and at most 99 after it: what was asked (subject, message, day to reply by, currency, delivery terms; for each item its words, specification, quantity, unit and day), where the sending of a revision stands (`sending`; the original is always `Recorded`, because its sending is the enquiry's), and what was answered (the supplier's own number, how long it is valid, remarks; for each item the price, currency, days, country of origin, what is offered, remarks), with what a person should look at (`notes`, `jsonb`). An item keeps its number in every version |
| `administration.supplier_quotation_mails`, `supplier_quotation_files` | The mails of a quotation, received and sent: when, who from, the subject and the text as plain text, and the message id, which is there once (a partial unique index), so that no mail is filed twice; and its files (from a mail, attached by a person, or a sheet that was sent), private and named at random. Not in the activity log |
| `administration.price_comparisons` | The suppliers' prices for one RFQ side by side, branch-scoped (the RFQ's branch) and not tied to a period: the company's own number (`PC-26-00001`), the RFQ, `Draft` or `Completed`, its latest version. One live comparison for an RFQ ([`adr/0069`](adr/0069-a-price-comparison-selects-a-supplier-for-each-item-and-keeps-the-prices-it-was-completed-with.md)) |
| `administration.price_comparison_revisions`, `price_comparison_lines` | Its versions (0 for the original): the currency, the exchange rates used with their day and whether a person typed them (`rates`, `jsonb`), remarks; and per item what it is (`key`: the RFQ's line, the company's item, or its exact words), the quantity and unit it is compared in, what a person decided (`choice`, the chosen supplier, the reason). Only once it is completed (a check keeps these together): who and when, the suppliers beside each other and what was pointed out (`jsonb`), how many items, how many with a supplier, and the total |
| `administration.price_comparison_offers` | Written when a comparison is completed, and only then: every supplier's offer for every item as it stood (the quotation, its version and its line; the price, currency, rate, converted price and amount; days, validity, origin, what was offered, remarks), whether it was the lowest and whether it is the one selected (one for an item, by a partial unique index). Taking the comparison back deletes them |
| `administration.charge_types` | The kinds of charges a cost sheet can have (shipping, customs duty), the company's own: code, name, description, active; code and name unique among live ones. A new company is made with six, and the seed gives them to one that has none ([`adr/0070`](adr/0070-a-cost-sheet-adds-charges-and-profit-to-the-selected-prices-and-is-approved-before-it-is-offered.md)) |
| `administration.cost_sheets` | What the customer is asked for the items of one RFQ, branch-scoped (the RFQ's branch) and not tied to a period: the company's own number (`CS-26-00001`), the RFQ, the price comparison its costs are from, `Draft`, `Submitted`, `Returned` or `Approved`, the role that approves it (kept from when it is submitted), why it was returned, its latest version. One live cost sheet for an RFQ ([`adr/0070`](adr/0070-a-cost-sheet-adds-charges-and-profit-to-the-selected-prices-and-is-approved-before-it-is-offered.md)) |
| `administration.cost_sheet_revisions`, `cost_sheet_charges` | Its versions (0 for the original): the profit percentage, the items that have one of their own (`item_profits`, `jsonb`), the exchange rates of the charges (`rates`, `jsonb`), remarks; and its charges, for the whole RFQ or for one item (`item_key`): the kind, a description, an amount in its currency or a percentage. Only while it is submitted or approved (a check keeps these together): who and when, the totals, what was pointed out, and beside each charge its kind's name then, the rate and what it came to. Cost, charges and profit are the total, by a check |
| `administration.cost_sheet_lines` | Written when a cost sheet is submitted, and only then: every item as it stood, with the selected supplier, its price, whether that was not the lowest and why, and what the item is offered at (cost, own charges, share of the charges for the whole RFQ, profit, unit price, amount: all of them or, for one that nobody quotes, none; that they add up is checked). Returning the sheet or taking it back deletes them |
| `administration.proposals` | What the customer of one RFQ is offered, branch-scoped (the RFQ's branch) and not tied to a period: the company's own number (`PRP-26-00001`), the RFQ, the cost sheet its prices are from, `Draft`, `Sent`, `Finalised` or `NotAccepted`, its latest version, when it was sent and answered last, the customer's order, why it was not accepted or reopened. One live proposal for an RFQ ([`adr/0071`](adr/0071-a-proposal-offers-the-approved-prices-to-the-customer-and-goes-through-revisions-until-it-is-finalised.md)) |
| `administration.proposal_revisions`, `proposal_terms` | Its versions (0 for the original, at most 99 after it): what the customer asked for, the validity, the VAT, the terms, who it is for, the mail with its addresses, the wording people put in for an item (`words`, `jsonb`), where the sending stands (`sending`) and how it was sent when no mail went; and the terms and conditions in their order. Only once it is sent (checks keep these together): the day, the currency, the total, the VAT and the total with it, and the last day it is valid |
| `administration.proposal_lines` | Written when a version is sent: every item as the customer read it, with its unit price and amount, or none for one that is not quoted. It names no supplier and holds no cost |
| `administration.proposal_mails`, `proposal_files` | The mails with the customer, received and sent, as plain text, with a message id that is there once (a partial unique index); and the files: the document exactly as it was sent, what came with a mail, the customer's order, and what a person attached. Private, named at random, not in the activity log. One that nothing names belongs to nobody and is thrown away |
| `administration.supplier_reply_inboxes` | One row for the whole organization: up to when its mailbox has been read, what is wrong when it cannot be, who is reading now, and how many mails could not be filed, with a mark of each that was counted (`counted_mails`, made from its message id, at most a hundred) so that none is counted twice ([`adr/0066`](adr/0066-one-mailbox-sends-to-suppliers-and-is-read-for-what-they-answer.md)). Bookkeeping: no company, not in the activity log |
| `identity.user_mail_accounts`, `mail_dispatches` | A person's own mail (address, name, the mailbox password encrypted, the proof of the address with only the hash of the code; `own_server`, `host`, `port`, `use_tls` when they send through a mail server of their own, [`adr/0054`](adr/0054-a-person-may-send-through-a-mail-server-of-their-own-and-finds-their-mail-in-operations-too.md)) and the memory of which sends were made, by sender and request id, with no address or text; neither audited column by column ([`adr/0048`](adr/0048-mail-is-sent-as-the-signed-in-person-with-their-own-mail-account.md)) |

The effective value of a setting is worked out by one pure function from the person's own value (`user_preferences`), the organization's default and the lock ([`adr/0034`](adr/0034-personalization-as-built.md)).

## The eight standard columns

Every table carries them, from one base class (`AuditableEntity`) and one EF convention (`ErpDbContext`), so a new table cannot leave one out.
`SchemaConventionTests` reads `information_schema` and fails if any table in any of the three schemas lacks one or has the wrong type.

| Column | Type | Filled |
|---|---|---|
| `id` | `bigint`, primary key | Before the insert, from the schema's `id_hilo` sequence (see below) |
| `created_by`, `created_at` | `bigint not null`, `timestamptz not null` | On insert: the acting user (or the system identity) and the time from `TimeProvider` |
| `modified_by`, `modified_at` | `bigint`, `timestamptz` | On every update |
| `deleted_by`, `deleted_at` | `bigint`, `timestamptz` | On soft delete |
| `is_deleted` | `boolean not null default false` | On soft delete |

- **Ids.** One `id_hilo` sequence per schema, starting at 1000 and stepping by 10; the application takes a block of ten and hands the ids out locally. Ids below 1000 are reserved for
  seeded rows, which is why the system user is `1`. `activity_logs` is the exception: its ids are an identity column, also from 1000.
- **Soft delete.** Deleting an entity sets the three delete columns instead. A named query filter (`SoftDelete`) hides such rows from every query. `IncludeDeleted()` and `OnlyDeleted()` lift only
  that filter; the parameterless `IgnoreQueryFilters()` is banned by an analyzer so nobody lifts company isolation by accident. Restoring goes through `AuditableEntity.Restore()`.
- **Concurrency.** PostgreSQL's own `xmin` is the row version, so there is no ninth column and a stale edit returns a conflict.
- **Names.** Physical names are snake_case (`created_by`); the C# properties keep the specification's names (`CreatedBy`).
- **Time.** Always UTC, always from an injected `TimeProvider`. `DateTime.UtcNow` and `DateTimeOffset.UtcNow` are banned by an analyzer.

## Company, branch and financial period scope (Stage 3B)

A table takes the base entity that matches what it is, and the platform does the rest: `CompanyEntity` (company data), `BranchEntity` (made in a branch), `FinancialPeriodEntity` (posted to a period), `BranchFinancialPeriodEntity` (both: transactions), or plain `AuditableEntity` (global master,
security and technical data, which carry none of these columns). Nobody declares `company_id`, `branch_id` or `financial_period_id` by hand, and an architecture rule refuses it. The reasons are [ADR 0016](adr/0016-working-context.md) and [ADR 0022](adr/0022-the-working-context-foundation-as-built.md).

| What the convention gives a scoped table | |
|---|---|
| `company_id` | `BIGINT NOT NULL`, indexed. Filtered on every read (the `Company` filter) |
| `branch_id` | `BIGINT NOT NULL`. Foreign key `(branch_id, company_id)` to the branch table `(id, company_id)`, delete restricted, indexed. Filtered on every read (the `Branch` filter): the selected branch, or with none selected the branches the user may use |
| `financial_period_id` | `BIGINT NOT NULL`. Foreign key `(financial_period_id, company_id)` to the period table `(id, company_id)`, delete restricted, indexed. Never filters a read: a document can refer to a record of another period |

Because `company_id` is in both keys, a row's company, branch and period cannot contradict each other, whatever wrote the row, raw SQL included. The tables they refer to are named by the service's DbContext (Administration's own `branches` and `financial_periods`; another service's replica of them).
`activity.activity_logs` keeps the three as plain nullable columns with no keys: the log lives in its own database and records what was.

The context has three states, so a forgotten context fails loudly instead of returning nothing or everything: **unset** (reading it throws), **scoped** (a company, and the branch and financial period the user selected, with the branches they may use) and **system**, which needs a reason from a short
allow-list (`SystemScopeReasons`) and must name the company, branch and period of everything it creates.

**Writes** are guarded on every save: a new row is stamped from the working context (which must therefore contain a branch and a period where the table needs them), a row that names another company, branch or period is refused, and no row ever moves. **A period-scoped row is written only while its
period is open and only on a date inside it**: the period is read `FOR SHARE` in the writing transaction, so closing a period waits for writes already under way and nothing is written after it. Everything but properties marked `[SettlementData]` is frozen with a closed period.
Refusals are `period.not_open`, `period.closed`, `period.locked` and `period.date_out_of_range`; a command that posts implements `IPostsToPeriod` and gets the same answer before its handler runs.

## From a change to the activity log

```
handler ─► DbContext.SaveChanges ─┬─ entity rows            (audit columns stamped by the interceptor)
                                  └─ outbox_messages row    (the activity event, in the SAME transaction)
                                         │ background dispatcher: batches, backoff, pause while the receiver is down
                                         ▼
        Audit service  POST /internal/v1/activity-events    (internal port 7203, X-Internal-Api-Key)
                                         ▼
        activitylog.activity.activity_logs                  (INSERT ... ON CONFLICT DO NOTHING; append-only)
```

1. **Capture.** `ErpSaveChangesInterceptor` runs three steps in one `SaveChanges`: `OrgWriteGuard`, then `AuditStamper` (stamps the columns; turns a delete into a soft delete and detects a restore), then
   `ActivityCapturer`, which writes one `OutboxMessage` per create, update, delete or restore. Because ids come from the sequence before the insert, the event carries the real id and the whole thing is one
   atomic save. Events for things that are not a row change (login, permission changes, later) go through `IActivityRecorder`: `Stage` joins the current unit of work, `RecordAsync` uses its own transaction.
2. **Delivery.** The dispatcher claims a batch with an optimistic lease (`xmin`), so several instances of a service never send the same message twice at once, and posts it over HTTP. Delivery is at least once.
   - *Outage* (unreachable, timeout, a 5xx, or a 401/403 that means the key is wrong): the destination is paused with exponential backoff (2 s doubling to 60 s). **The events' attempt counters do not move**:
     an outage is not their fault, so nothing is ever lost or parked because the Audit service was down.
   - *Rejection* (the receiver judged that one event invalid): only that event counts an attempt, is retried after a growing wait, and is **parked** after five rejections. A parked event is kept, alerted on, and can be re-queued.
   - Delivered rows are physically deleted after 14 days (the stated exemption from the audit-column rule: the activity log is the durable record).
   - `OutboxHealthCheck` reports *Degraded* when events are parked or the oldest undelivered one is older than the lag threshold.
3. **Ingestion.** The Audit service reads a batch of raw JSON events and judges each one on its own: malformed ones are rejected with the JSON path of the problem, the rest are stored. `ActivityPayloadScrubber`
   removes the values of keys containing `password`, `token`, `secret`, `apikey`, `authorization`, `cookie`, `connectionstring`, `credential`, `privatekey` or `signingkey` (at any depth) and truncates strings longer than
   2000 characters, so a sender's mistake cannot put a secret in the log. A repeat of an event already stored (the same source and event id) is ignored.
4. **Immutability.** There is no update or delete endpoint, the application role has no `UPDATE`/`DELETE` privilege, and a trigger refuses both for everyone, the owner included.

`activity_logs` is indexed for the Activity Log screen (Stage 7): time, user, organization, record (history of one record), module/section, activity type and correlation id, plus a unique index on the event id for idempotency.
Monthly partitioning is deferred on purpose (plan, section 2.3).

## What proves it

| Claim | Test |
|---|---|
| Every table has the eight columns with the right types; ids start at 1000; there is no physical `xmin` column | `SchemaConventionTests` |
| Each role can do what it should and nothing else, including the append-only trigger | `PrivilegeTests` |
| Stamping, soft delete, restore | `AuditStampingTests` |
| Company and branch isolation on reads and writes; the three-state context | `OrgScopeTests` |
| The event is written with the change or not at all | `ActivityCaptureTests` |
| Outage versus rejection, parking, leases, purge | `OutboxDispatcherTests` |
| Stale edits conflict | `ConcurrencyTests` |
| Scrubbing, per-event validation, idempotent storage | `ActivityPayloadScrubberTests`, `IngestionTests` |
| Every scope column is `BIGINT NOT NULL` and indexed, under a composite key to the table it refers to, beside a `company_id`; the activity log's columns are plain; the database refuses a row whose company, branch and period disagree | `ScopeColumnConventionTests`, `PeriodGuardTests` |
| Reads and writes are isolated by company and branch; a user with no branch selected sees only their branches; an unstated access is refused | `OrgScopeTests` |
| A period-scoped write needs an open period and a date inside it; frozen rows; a close waits for a write in flight and a write waits for a close in progress (two connections) | `PeriodGuardTests`, `PostingGuardTests`, `PeriodRulesTests` |
| An entry carries the period of the record it is about and no other; a status an entity changes raises exactly one named entry | `PeriodActivityTests`, `ActivityPipelineTests` |
| Nobody hand-writes a scope column; period-scoped entities state their date | `ScopeRules` |
| A change in Identity or Administration reaches `activitylog`; redelivery stores nothing twice; an outage loses nothing; a wrong key is an outage, not a rejection; a malformed event is rejected alone | `ActivityPipelineTests` |
| Sign-in, failure, theft, password change and sign-out reach the log, and no password, token or hash is anywhere in it | `AuthenticationActivityTests` |
| The housekeeping deletes only what is old, in the right order, as the application role | `IdentityMaintenanceTests` |

These run against the real `mainDB_test` and `activitylog_test`, brought up to date automatically before the run. There is no mock of PostgreSQL anywhere: the schema, the privileges and the trigger are the point.

## Production

- PostgreSQL must authenticate with `scram-sha-256`; the local `trust` setting is for development only. The passwords generated by `setup-local.sh` are then real.
- Run the `DbMigrator` as part of a deployment, with `ConnectionStrings__MainOwner` and `ConnectionStrings__ActivityOwner` in its environment, then start the services (which hold only their application role).
- Moving `activitylog` to another server is a change to `ConnectionStrings:Audit` and the migrator's `ConnectionStrings:ActivityOwner`.
