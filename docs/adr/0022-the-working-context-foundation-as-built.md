# 0022. The working-context foundation as built: branch access, the period table, the share lock, named activities

Status: Accepted (2026-12-09). Built in Stage 3B. Refines [0016](0016-working-context.md); the decisions there stand.

## Context

0016 decided what the foundation does. Building it meant choosing how, in four places that every later module and every service inherits.

## Decision

**Branch access.** `OrgContext` carries, beside the selected branch and period, which branches the user may use in the company: `BranchAccess` is all of them (including branches added later), a list, or none. With a branch selected a query
filters on that branch; with none selected, on the user's branches. If the access was not stated, branch data is refused rather than guessed: "all" would leak and "none" would hide the fault. A selected branch outside the list cannot be set. The context
middleware of Stage 5 fills it from the security snapshot. Writing a new branch row needs a selected branch even when the user may use every branch.

**The tables the scope columns refer to.** A service's DbContext names them (`BranchEntityType`, `FinancialPeriodEntityType`); a model with a scoped entity and no table to refer to does not build. The platform adds the key `(id, company_id)` to each, the composite
foreign keys (delete restricted) from every scoped table, `BIGINT NOT NULL` columns, and an index on `company_id`. The period table's entity implements `IFinancialPeriodRecord` (code, name, dates, status, active) and the platform stores its status as text. That
contract is all the posting checks read, so Administration's real table and another service's replica serve alike.

**The share lock.** Before a period-scoped row is written, its period is read with `SELECT ... FOR SHARE` in the writing transaction; if the save has none, the save's interceptor opens one and commits or rolls it back with the save. A close or lock of the period is an `UPDATE`, so it waits for
writes under way, and a write that arrives after it sees the period closed. A foreign key's own lock does not conflict with an update of the status, which is why the explicit lock exists. Periods are locked in id order, so two saves cannot wait for each other. Two connections prove it, and with the
lock removed the tests fail.

**Frozen means frozen.** Every change to a row of a period that is not open is refused, except changes to properties marked `[SettlementData]` (an invoice's paid amount). The command pipeline asks the same questions first (`IPostsToPeriod`), and both ask through `PeriodRules`, so the codes and the words are the same
wherever the refusal is caught. A line with no date of its own is posted on its parent's date; loaded without its parent it still answers to the period's status, and the parent checks the date when it is saved.

**Named activities.** An entity raises one by itself (`Raise(...)` in `Close()`), written in the same save whether or not a column changed. `[RecordedByActivity]` leaves the status out of the generic update, so one action makes exactly one entry and a status cannot change without it.
The entry carries the period it is about, never the period selected in the header.

## Consequences

A service with branch-scoped data must name its branch table, and one with period-scoped data its period table (Administration's in Stages 5 and 5B; a replica elsewhere). An architecture rule refuses a hand-written `BranchId` or `FinancialPeriodId` and a period-scoped entity that does not say its date.

Saving rows of a period costs one primary-key read with a row lock per distinct period, inside a transaction the save would have had anyway. The `activity` log gains one nullable column and a partial index (one Audit migration).
