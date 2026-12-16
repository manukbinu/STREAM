# 0062. Every list opens with the newest record first

Status: Accepted (2026-12-16). Refines 0028 (a list lives in the address), which left the order a list opens in to each screen.

## Decision

**A menu entry opens its table with the record that was made last at the top**, so what a person has just added is the first thing they see and not a row on a later page of an alphabet. Every list screen gives `injectListQuery` `defaultSort: NEWEST_FIRST` (`{ by: 'createdAt', direction: 'desc' }`, from `@erp/ui`) and has `'createdAt'` among its `sortKeys`. The address still says only what differs from the default: `/operations/suppliers` is the list at its start, `?sort=code:asc` is a person's own choice, `?sort=createdAt:asc` is the oldest first, and the menu entry opens the list at its start again. Pressing a column's header sorts by that column as before; no column was added for it. The lists are Company, Branch, User, Role, Country, Financial year, Financial period, Customer, Supplier, Payment schedule, Terms and conditions, Document type, RFQ type, Item, Item group, Manufacturer and Unit of measure.

**Every list's API takes `createdAt`** (`sortBy=createdAt&sortDirection=desc`), and `deletedAt` for the records it lists with `status=deleted`. The order is the moment the record was made, then, for records saved together, the order the list is usually read in (its code, name or number, the calendar), then the id (`ListSupport.OrderedByMoment`; Identity's `SortMap` has the two keys too). Records saved together share their moment (one `TimeProvider` reading per save): the twelve periods of a year, the rows of an imported file and the countries a new server starts with. A tie that ended in the id alone would show them backwards (December first, Z first), so they keep their usual order inside the moment, and the newest moment comes first. Paging is as stable as before: the id still ends every order.

**What is already the same rule, and what is not newest-created.** The RFQ list opens by number, newest first: the number is the year and a running number taken in the transaction that saves the RFQ, so it is the order the RFQs were made in (its `createdAt` is offered as well). The activity log opens newest first by time (0033). **Deleted records** open with the record that was deleted last at the top (`LAST_DELETED_FIRST`, `sortBy=deletedAt`), because what a person looks for there is what they have just deleted; every kind of record answers it, the deleted themes included.

**What does not change.** A request that names no sort (a list read by something other than its screen) still gets the list's own order: the screens always send theirs, and so do print and export (0050), so a printed list is in the order of the screen. Dropdowns, pickers and the lists inside a record's window keep the order they had (alphabetical, by ID, by line).

## Consequences

A new list screen follows the rule: `defaultSort: NEWEST_FIRST`, `'createdAt'` in `sortKeys`, and `"createdat"` and `"deletedat"` in its handler's sort, through `OrderedByMoment` with the key the list is read in. `ListsOpenNewestFirstTests` makes three records of each list and reads them newest first, oldest first and by when they were deleted: add the new list to it. A list that has seeded rows, countries for one, shows the ones a person adds above them; the seeded ones keep the alphabet.
